using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FileBench.Core.Operations;

namespace FileBench.Operations;

/// <summary>
/// Append-only journal, one JSON line per state, flushed to disk before returning. Stands in for SQLite.
/// An unfinished last line (crash while writing) is cut off; any other damage stops all moves.
/// The file stays open, so a second instance cannot use it at the same time.
/// </summary>
public sealed class FileOperationJournal(string path) : IOperationJournal, IDisposable
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false), new ExactText() },
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    private readonly Lock _gate = new();
    private readonly List<JournalEntry> _entries = [];
    private FileStream? _stream;

    public IReadOnlyList<JournalEntry> Entries
    {
        get
        {
            lock (_gate)
            {
                Open();
                return _entries.ToArray();
            }
        }
    }

    public void Write(JournalEntry entry)
    {
        lock (_gate)
        {
            var stream = Open();
            byte[] line = [.. JsonSerializer.SerializeToUtf8Bytes(entry, Options), (byte)'\n'];
            var before = stream.Length;
            try
            {
                stream.Position = before;
                stream.Write(line);
                stream.Flush(flushToDisk: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                try
                {
                    stream.SetLength(before);
                }
                catch (IOException)
                {
                    // The next open cuts an unfinished line.
                }

                try
                {
                    Close();
                }
                catch (IOException)
                {
                    _stream = null;
                }

                throw new JournalException("The journal could not be written.", e);
            }

            Keep(entry);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            Close();
        }
    }

    private FileStream Open()
    {
        if (_stream is not null)
        {
            return _stream;
        }

        FileStream? stream = null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);

            var end = Array.LastIndexOf(bytes, (byte)'\n') + 1;
            _entries.Clear();
            for (var start = 0; start < end;)
            {
                var next = Array.IndexOf(bytes, (byte)'\n', start);
                Keep(JsonSerializer.Deserialize<JournalEntry>(bytes.AsSpan(start, next - start), Options)
                    ?? throw new JsonException());
                start = next + 1;
            }

            if (end < bytes.Length)
            {
                stream.SetLength(end);
                stream.Flush(flushToDisk: true);
            }

            return _stream = stream;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException)
        {
            stream?.Dispose();
            throw new JournalException("The journal could not be opened.", e);
        }
    }

    private void Keep(JournalEntry entry)
    {
        var index = _entries.FindIndex(e => e.Id == entry.Id);
        if (index < 0)
        {
            _entries.Add(entry);
        }
        else
        {
            _entries[index] = entry;
        }
    }

    private void Close()
    {
        _stream?.Dispose();
        _stream = null;
    }

    /// <summary>
    /// File names may hold unpaired surrogates, which JSON text would replace. Such a string is kept as
    /// its UTF-16 bytes behind a NUL, which no path contains.
    /// </summary>
    private sealed class ExactText : JsonConverter<string>
    {
        private const string Marker = "\0utf16:";

        public override string Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var text = reader.GetString()!;
            return text.StartsWith(Marker, StringComparison.Ordinal)
                ? new string(MemoryMarshal.Cast<byte, char>(Convert.FromBase64String(text[Marker.Length..])))
                : text;
        }

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            var rest = value.AsSpan();
            while (rest.Length > 0)
            {
                if (Rune.DecodeFromUtf16(rest, out _, out var used) != OperationStatus.Done)
                {
                    writer.WriteStringValue(
                        Marker + Convert.ToBase64String(MemoryMarshal.AsBytes(value.AsSpan())));
                    return;
                }

                rest = rest[used..];
            }

            writer.WriteStringValue(value);
        }
    }
}
