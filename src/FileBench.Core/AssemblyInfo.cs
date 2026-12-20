using System.Runtime.CompilerServices;

// Only Operations can construct move plans; the UI cannot forge one.
[assembly: InternalsVisibleTo("FileBench.Operations")]
