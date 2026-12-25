using System.Runtime.InteropServices;
using FileBench.Core.Collections;
using FileBench.Core.Files;
using FileBench.Core.Operations;
using Microsoft.Data.Sqlite;

namespace FileBench.Windows.Storage;

/// <summary>
/// One database for the catalog and the operation journal. Held exclusively while open, so a second
/// instance cannot use it. Commits are on disk before they return. A database that is damaged, foreign
/// or newer is never changed. Paths are kept as UTF-16 bytes, because file names need not be valid text.
/// </summary>
public sealed class SqliteStore(string path) : IOperationJournal, ICatalogStore, IDisposable
{
    private const int ApplicationId = 0x46424E43;
    private const int SchemaVersion = 2;

    private const string Schema = """
        CREATE TABLE files (
            id TEXT PRIMARY KEY, volume INTEGER, id_high INTEGER, id_low INTEGER, path BLOB NOT NULL,
            size INTEGER NOT NULL, written INTEGER NOT NULL, sha TEXT, disposition TEXT NOT NULL,
            missing INTEGER NOT NULL, filed INTEGER NOT NULL, first_seen INTEGER NOT NULL);
        CREATE TABLE collections (id TEXT PRIMARY KEY, name BLOB NOT NULL);
        CREATE TABLE links (file_id TEXT NOT NULL, collection_id TEXT NOT NULL, PRIMARY KEY (file_id, collection_id));
        CREATE TABLE holders (
            volume INTEGER NOT NULL, id_high INTEGER NOT NULL, id_low INTEGER NOT NULL, file_id TEXT NOT NULL,
            PRIMARY KEY (volume, id_high, id_low));
        CREATE TABLE operations (
            id TEXT PRIMARY KEY, file_id TEXT NOT NULL, undoes_id TEXT, volume INTEGER, id_high INTEGER,
            id_low INTEGER, source BLOB NOT NULL, size INTEGER NOT NULL, written INTEGER NOT NULL, sha TEXT,
            target BLOB NOT NULL, state TEXT NOT NULL, code TEXT NOT NULL, started INTEGER NOT NULL,
            finished INTEGER, source_folder BLOB);
        """;

    // Applied in order to a new database too, so there is one path to the current schema.
    private static readonly string[] Upgrades =
    [
        """
        ALTER TABLE files ADD COLUMN note BLOB;
        CREATE TABLE versions (
            id TEXT PRIMARY KEY, old_id TEXT NOT NULL, new_id TEXT NOT NULL, state TEXT NOT NULL,
            automatic INTEGER NOT NULL, found INTEGER NOT NULL, removed TEXT NOT NULL, added TEXT NOT NULL,
            held INTEGER NOT NULL, scope BLOB);
        CREATE TABLE auto_folders (path BLOB PRIMARY KEY);
        CREATE TABLE auto_collections (id TEXT PRIMARY KEY);
        """,
    ];

    private readonly Lock _gate = new();

    // Set when the catalog could not be read: then nothing else may write either.
    private StoreError? _unusable;
    private SqliteConnection? _connection;

    // What the database holds, so a save writes only what differs.
    private Saved? _saved;

    /// <summary>Opens and reads the database. Null when it can be used.</summary>
    public StoreError? Check()
    {
        lock (_gate)
        {
            try
            {
                Load();
                return null;
            }
            catch (StoreException e)
            {
                return e.Error;
            }
        }
    }

    public IReadOnlyList<JournalEntry> Entries
    {
        get
        {
            lock (_gate)
            {
                return Journal(connection => Query(connection, "SELECT * FROM operations ORDER BY rowid", ReadEntry));
            }
        }
    }

    public void Write(JournalEntry entry)
    {
        lock (_gate)
        {
            Journal(connection =>
            {
                Insert(connection, entry);
                return true;
            });
        }
    }

    /// <summary>
    /// Takes over the entries of an earlier journal, all or none, and only while this one is empty.
    /// Throws <see cref="JournalException"/>.
    /// </summary>
    public bool Import(IOperationJournal earlier)
    {
        lock (_gate)
        {
            // Looked at first: a damaged old journal does not matter once this one has entries.
            if (Entries.Count > 0)
            {
                return false;
            }

            var entries = earlier.Entries;
            return Journal(connection =>
            {
                using var transaction = connection.BeginTransaction();
                foreach (var entry in entries)
                {
                    Insert(connection, entry);
                }

                transaction.Commit();
                return true;
            });
        }
    }

    public CatalogState Load()
    {
        lock (_gate)
        {
            try
            {
                return Read();
            }
            catch (StoreException e)
            {
                _unusable = e.Error;
                throw;
            }
        }
    }

    private CatalogState Read() => Run(connection =>
            {
                var state = new CatalogState(
                    Query(connection, "SELECT * FROM files ORDER BY rowid", ReadRecord),
                    Query(connection, "SELECT * FROM collections ORDER BY rowid",
                        r => new Collection(ReadId(r, "id"), ReadText(r, "name")!)),
                    Query(connection, "SELECT * FROM links",
                        r => new CollectionLink(ReadId(r, "file_id"), ReadId(r, "collection_id"))),
                    Query(connection, "SELECT * FROM holders",
                        r => new IdentityHolder(ReadIdentity(r)!.Value, ReadId(r, "file_id"))))
                {
                    Versions = Query(connection, "SELECT * FROM versions ORDER BY rowid", ReadVersion),
                    AutoFolders = Query(connection, "SELECT * FROM auto_folders", r => ReadText(r, "path")!),
                    AutoCollections = Query(connection, "SELECT * FROM auto_collections", r => ReadId(r, "id")),
                };

                // A record a candidate points to has to exist.
                var ids = state.Files.Select(f => f.Id).ToHashSet();
                if (state.Versions.Any(v => !ids.Contains(v.OldFileId) || !ids.Contains(v.NewFileId)))
                {
                    throw new FormatException("versions");
                }

                _saved = new Saved(state);
                return state;
            });

    public void Save(CatalogState state)
    {
        lock (_gate)
        {
            if (_saved is null)
            {
                Load();
            }

            Run(connection =>
            {
                var before = _saved!;
                var after = new Saved(state);
                using var transaction = connection.BeginTransaction();

                foreach (var file in state.Files.Where(f => before.Files.GetValueOrDefault(f.Id) != f))
                {
                    Execute(connection, """
                        INSERT INTO files VALUES ($id, $volume, $high, $low, $path, $size, $written, $sha,
                            $disposition, $missing, $filed, $seen, $note)
                        ON CONFLICT(id) DO UPDATE SET volume = $volume, id_high = $high, id_low = $low,
                            path = $path, size = $size, written = $written, sha = $sha,
                            disposition = $disposition, missing = $missing, filed = $filed, first_seen = $seen,
                            note = $note
                        """,
                        [.. Snapshot(file.Snapshot), ("$id", Id(file.Id)), ("$path", Bytes(file.Path)),
                            ("$disposition", file.Disposition.ToString()), ("$missing", file.IsMissing),
                            ("$filed", file.IsFiled), ("$seen", file.FirstSeenUtc.Ticks), ("$note", Bytes(file.Note))]);
                }

                foreach (var collection in state.Collections
                             .Where(c => before.Collections.GetValueOrDefault(c.Id) != c))
                {
                    Execute(connection, """
                        INSERT INTO collections VALUES ($id, $name) ON CONFLICT(id) DO UPDATE SET name = $name
                        """, ("$id", Id(collection.Id)), ("$name", Bytes(collection.Name)));
                }

                foreach (var link in after.Links.Except(before.Links))
                {
                    Execute(connection, "INSERT OR IGNORE INTO links VALUES ($file, $collection)",
                        ("$file", Id(link.FileId)), ("$collection", Id(link.CollectionId)));
                }

                foreach (var link in before.Links.Except(after.Links))
                {
                    Execute(connection, "DELETE FROM links WHERE file_id = $file AND collection_id = $collection",
                        ("$file", Id(link.FileId)), ("$collection", Id(link.CollectionId)));
                }

                foreach (var holder in after.Holders.Except(before.Holders))
                {
                    Execute(connection, """
                        INSERT INTO holders VALUES ($volume, $high, $low, $file)
                        ON CONFLICT(volume, id_high, id_low) DO UPDATE SET file_id = $file
                        """, [.. Identity(holder.Identity), ("$file", Id(holder.FileId))]);
                }

                foreach (var version in state.Versions.Where(v => before.Versions.GetValueOrDefault(v.Id) != v))
                {
                    Execute(connection, """
                        INSERT INTO versions VALUES ($id, $old, $new, $state, $automatic, $found, $removed,
                            $added, $held, $scope)
                        ON CONFLICT(id) DO UPDATE SET state = $state, automatic = $automatic,
                            removed = $removed, added = $added, held = $held, scope = $scope
                        """,
                        ("$id", Id(version.Id)), ("$old", Id(version.OldFileId)), ("$new", Id(version.NewFileId)),
                        ("$state", version.State.ToString()), ("$automatic", version.Automatic),
                        ("$found", version.FoundUtc.Ticks), ("$removed", string.Join(',', version.Removed.Select(Id))),
                        ("$added", string.Join(',', version.Added.Select(Id))), ("$held", version.HeldCarried),
                        ("$scope", version.ScopeFolder is { } scope ? Bytes(scope) : null));
                }

                foreach (var folder in after.Folders.Except(before.Folders))
                {
                    Execute(connection, "INSERT OR IGNORE INTO auto_folders VALUES ($path)", ("$path", Bytes(folder)));
                }

                foreach (var folder in before.Folders.Except(after.Folders))
                {
                    Execute(connection, "DELETE FROM auto_folders WHERE path = $path", ("$path", Bytes(folder)));
                }

                foreach (var id in after.Automatic.Except(before.Automatic))
                {
                    Execute(connection, "INSERT OR IGNORE INTO auto_collections VALUES ($id)", ("$id", Id(id)));
                }

                foreach (var id in before.Automatic.Except(after.Automatic))
                {
                    Execute(connection, "DELETE FROM auto_collections WHERE id = $id", ("$id", Id(id)));
                }

                transaction.Commit();
                _saved = after;
                return true;
            });
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _connection?.Dispose();
            _connection = null;
        }
    }

    private T Journal<T>(Func<SqliteConnection, T> work)
    {
        try
        {
            return Run(work);
        }
        catch (StoreException e)
        {
            throw new JournalException("The journal cannot be used.", e) { Error = e.Error };
        }
    }

    private T Run<T>(Func<SqliteConnection, T> work)
    {
        if (_unusable is { } unusable)
        {
            throw new StoreException(unusable);
        }

        try
        {
            return work(Open());
        }
        catch (SqliteException e)
        {
            throw new StoreException(e.SqliteErrorCode switch
            {
                5 or 6 => StoreError.InUse,
                11 or 26 => StoreError.Corrupt,
                _ => StoreError.Unavailable,
            }, e);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new StoreException(StoreError.Unavailable, e);
        }
        catch (Exception e) when (e is FormatException or InvalidCastException or ArgumentException
            or InvalidOperationException)
        {
            // A stored value that does not read back.
            throw new StoreException(StoreError.Corrupt, e);
        }
    }

    private SqliteConnection Open()
    {
        if (_connection is not null)
        {
            return _connection;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(path),
            Pooling = false,
            DefaultTimeout = 1,
        }.ToString());
        try
        {
            connection.Open();

            // In this mode the lock taken here is kept until the connection closes.
            Execute(connection, "PRAGMA locking_mode = EXCLUSIVE");
            Execute(connection, "BEGIN EXCLUSIVE");
            Execute(connection, "COMMIT");
            Execute(connection, "PRAGMA synchronous = FULL");

            var version = Number(connection, "PRAGMA user_version");
            var owner = Number(connection, "PRAGMA application_id");
            if (version == 0 && owner == 0 && Number(connection, "SELECT count(*) FROM sqlite_master") == 0)
            {
                using var transaction = connection.BeginTransaction();
                Execute(connection, Schema);
                Execute(connection, $"PRAGMA application_id = {ApplicationId}");
                Execute(connection, "PRAGMA user_version = 1");
                transaction.Commit();
                Upgrade(connection, 1);
            }
            else if (owner != ApplicationId || version < 1)
            {
                throw new StoreException(StoreError.Corrupt);
            }
            else if (version > SchemaVersion)
            {
                throw new StoreException(StoreError.NewerVersion);
            }
            else if (Query(connection, "PRAGMA quick_check", r => r.GetString(0)) is not ["ok"])
            {
                throw new StoreException(StoreError.Corrupt);
            }
            else
            {
                Upgrade(connection, version);
            }

            return _connection = connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static void Upgrade(SqliteConnection connection, long from)
    {
        for (var version = from; version < SchemaVersion; version++)
        {
            using var transaction = connection.BeginTransaction();
            Execute(connection, Upgrades[version - 1]);
            Execute(connection, $"PRAGMA user_version = {version + 1}");
            transaction.Commit();
        }
    }

    private static VersionRecord ReadVersion(SqliteDataReader r) => new(
        ReadId(r, "id"), ReadId(r, "old_id"), ReadId(r, "new_id"), ReadName<CandidateState>(r, "state"),
        (long)r["automatic"] != 0, Utc((long)r["found"]))
    {
        Removed = Ids((string)r["removed"]),
        Added = Ids((string)r["added"]),
        HeldCarried = (long)r["held"] != 0,
        ScopeFolder = ReadText(r, "scope"),
    };

    private static Guid[] Ids(string list) =>
        list.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToArray();

    private static void Insert(SqliteConnection connection, JournalEntry entry) => Execute(connection, """
        INSERT INTO operations VALUES ($id, $file, $undoes, $volume, $high, $low, $source, $size, $written,
            $sha, $target, $state, $code, $started, $finished, $folder)
        ON CONFLICT(id) DO UPDATE SET state = $state, code = $code, finished = $finished
        """,
        [.. Snapshot(entry.Source), ("$id", Id(entry.Id)), ("$file", Id(entry.FileId)),
            ("$undoes", entry.UndoesId is { } undoes ? Id(undoes) : null), ("$source", Bytes(entry.Source.Path)),
            ("$target", Bytes(entry.TargetPath)), ("$state", entry.State.ToString()),
            ("$code", entry.Code.ToString()), ("$started", entry.StartedUtc.Ticks),
            ("$finished", entry.FinishedUtc?.Ticks),
            ("$folder", entry.SourceFolderPath is { } folder ? Bytes(folder) : null)]);

    private static JournalEntry ReadEntry(SqliteDataReader r) => new(
        ReadId(r, "id"),
        ReadId(r, "file_id"),
        r["undoes_id"] is string undoes ? Guid.Parse(undoes) : null,
        ReadSnapshot(r, "source"),
        ReadText(r, "target")!,
        ReadName<JournalState>(r, "state"),
        ReadName<OperationCode>(r, "code"),
        Utc((long)r["started"]),
        r["finished"] is long finished ? Utc(finished) : null)
    {
        SourceFolderPath = ReadText(r, "source_folder"),
    };

    private static FileRecord ReadRecord(SqliteDataReader r) => new(
        ReadId(r, "id"),
        ReadSnapshot(r, "path"),
        ReadName<FileDisposition>(r, "disposition"),
        (long)r["missing"] != 0,
        Utc((long)r["first_seen"]))
    {
        IsFiled = (long)r["filed"] != 0,
        Note = ReadText(r, "note") ?? "",
    };

    private static FileSnapshot ReadSnapshot(SqliteDataReader r, string pathColumn) => new(
        ReadText(r, pathColumn)!, ReadIdentity(r), (long)r["size"], Utc((long)r["written"]), r["sha"] as string);

    private static FileIdentity? ReadIdentity(SqliteDataReader r) => r["volume"] is long volume
        ? new FileIdentity((ulong)volume, (ulong)(long)r["id_high"], (ulong)(long)r["id_low"])
        : null;

    private static (string, object?)[] Identity(FileIdentity? identity) =>
    [
        ("$volume", identity is { } a ? (long)a.VolumeSerial : null),
        ("$high", identity is { } b ? (long)b.IdHigh : null),
        ("$low", identity is { } c ? (long)c.IdLow : null),
    ];

    private static (string, object?)[] Snapshot(FileSnapshot snapshot) =>
        [.. Identity(snapshot.Identity), ("$size", snapshot.Size), ("$written", snapshot.LastWriteUtc.Ticks),
            ("$sha", snapshot.Sha256)];

    private static string Id(Guid id) => id.ToString("N");

    private static Guid ReadId(SqliteDataReader r, string column) => Guid.Parse((string)r[column]);

    private static byte[] Bytes(string text) => MemoryMarshal.AsBytes(text.AsSpan()).ToArray();

    private static string? ReadText(SqliteDataReader r, string column) =>
        r[column] is byte[] bytes ? new string(MemoryMarshal.Cast<byte, char>(bytes)) : null;

    private static T ReadName<T>(SqliteDataReader r, string column) where T : struct, Enum
    {
        var name = (string)r[column];
        return Enum.TryParse<T>(name, out var value) && value.ToString() == name
            ? value
            : throw new FormatException(column);
    }

    private static DateTime Utc(long ticks) => new(ticks, DateTimeKind.Utc);

    private static SqliteCommand Command(
        SqliteConnection connection, string sql, params (string Name, object? Value)[] values)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }

    private static void Execute(SqliteConnection connection, string sql, params (string, object?)[] values)
    {
        using var command = Command(connection, sql, values);
        command.ExecuteNonQuery();
    }

    private static long Number(SqliteConnection connection, string sql)
    {
        using var command = Command(connection, sql);
        return (long)command.ExecuteScalar()!;
    }

    private static List<T> Query<T>(SqliteConnection connection, string sql, Func<SqliteDataReader, T> read)
    {
        using var command = Command(connection, sql);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(read(reader));
        }

        return rows;
    }

    private sealed class Saved(CatalogState state)
    {
        public Dictionary<Guid, FileRecord> Files { get; } = state.Files.ToDictionary(f => f.Id);

        public Dictionary<Guid, Collection> Collections { get; } = state.Collections.ToDictionary(c => c.Id);

        public HashSet<CollectionLink> Links { get; } = [.. state.Links];

        public HashSet<IdentityHolder> Holders { get; } = [.. state.Holders];

        public Dictionary<Guid, VersionRecord> Versions { get; } = state.Versions.ToDictionary(v => v.Id);

        public HashSet<string> Folders { get; } = [.. state.AutoFolders];

        public HashSet<Guid> Automatic { get; } = [.. state.AutoCollections];
    }
}
