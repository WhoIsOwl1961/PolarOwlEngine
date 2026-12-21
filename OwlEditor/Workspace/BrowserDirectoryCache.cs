namespace OwlEditor;

// Снимок метаданных файлов: дерево и плитки используют одни и те же данные.
// Сбор снимка выполняется вне потока кадра; обращения к диску не зависят от частоты кадров.
internal sealed class BrowserDirectoryCache
{
    internal sealed record Entry(string Path, string Name, bool IsFolder, string Extension, DateTime Stamp);
    internal sealed record Snapshot(bool Exists, Entry[] Entries, Entry[] Folders);

    private sealed class Slot
    {
        public Snapshot? Value;
        public Task<Snapshot>? Pending;
        public long NextAt, SeenAt;
        public int Revision, RequestRevision;
    }

    private const int RefreshMs = 1000, RetentionMs = 30000, MaxPending = 4;
    private readonly Dictionary<string, Slot> _slots = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Slot> _pending = [];
    private long _nextPrune;
    private int _revision = 1;

    public void Invalidate() => _revision++;

    public Snapshot? Get(string path)
    {
        long now = Environment.TickCount64;
        for (int i = _pending.Count - 1; i >= 0; --i)
        {
            Slot done = _pending[i];
            if (done.Pending is not { IsCompleted: true } task)
                continue;
            // После импорта, переименования или удаления старый запрос может завершиться позже.
            // Не подменяем им снимок после явного обновления.
            if (done.RequestRevision == _revision && task.IsCompletedSuccessfully)
            {
                done.Value = task.Result;
                done.Revision = _revision;
                done.NextAt = now + RefreshMs;
            }
            done.Pending = null;
            _pending.RemoveAt(i);
        }

        if (now >= _nextPrune)
        {
            _nextPrune = now + RefreshMs;
            foreach (string key in _slots.Where(pair => pair.Value.Pending is null &&
                         now - pair.Value.SeenAt > RetentionMs).Select(pair => pair.Key).ToArray())
                _slots.Remove(key);
        }

        if (!_slots.TryGetValue(path, out Slot? slot))
            _slots.Add(path, slot = new Slot());
        slot.SeenAt = now;
        if (slot.Pending is null && _pending.Count < MaxPending &&
            (slot.Value is null || slot.Revision != _revision || now >= slot.NextAt))
        {
            slot.RequestRevision = _revision;
            slot.Pending = Task.Run(() => Read(path));
            _pending.Add(slot);
        }
        // Пока диск занят, на экране остаётся последний корректный снимок.
        return slot.Value;
    }

    private static Snapshot Read(string path)
    {
        try
        {
            var entries = new List<Entry>();
            foreach (FileSystemInfo item in new DirectoryInfo(path).EnumerateFileSystemInfos())
            {
                if (item.Name.StartsWith('.')) continue;
                bool folder = (item.Attributes & FileAttributes.Directory) != 0;
                entries.Add(new Entry(item.FullName, item.Name, folder,
                    folder ? "" : item.Extension.ToLowerInvariant(),
                    folder ? default : item.LastWriteTimeUtc));
            }
            entries.Sort((a, b) => a.IsFolder == b.IsFolder
                ? StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name)
                : a.IsFolder ? -1 : 1);
            return new Snapshot(true, entries.ToArray(), entries.Where(e => e.IsFolder).ToArray());
        }
        catch (DirectoryNotFoundException) { return new Snapshot(false, [], []); }
        catch (Exception) { return new Snapshot(true, [], []); }
    }
}
