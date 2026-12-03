using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace TVListFetcher.Core
{
    /// <summary>
    /// 取得したプレイリストを端末（アプリ専用フォルダー）に保存する。
    /// ・取得したときハッシュ（SHA-256）が違えば上書き
    /// ・保存数が上限（標準10）を超えたら「最後に再生した日」が古いものから消す
    /// ・アプリ専用フォルダーなので、アンインストールで全部消える
    /// </summary>
    public sealed class PlaylistStore
    {
        public const int DefaultMaxCount = 10;

        public sealed class Entry
        {
            public string Key { get; set; } = "";
            public string Sha256 { get; set; } = "";
            public long FetchedAt { get; set; }   // UNIX ミリ秒
            public long LastPlayed { get; set; }  // UNIX ミリ秒
        }

        private readonly string _dir;
        private readonly string _indexPath;
        private readonly Dictionary<string, Entry> _entries = new();
        private readonly object _lock = new();

        public PlaylistStore(string filesDir)
        {
            _dir = Path.Combine(filesDir, "playlists");
            _indexPath = Path.Combine(_dir, "index.tsv");
            Directory.CreateDirectory(_dir);
            LoadIndex();
        }

        public static string FileNameFor(string key) => key + ".m3u8";

        public string PathFor(string key)
        {
            if (!CountryCatalog.IsValidKey(key)) throw new ArgumentException("不正なキー", nameof(key));
            return Path.Combine(_dir, FileNameFor(key));
        }

        public int Count { get { lock (_lock) return _entries.Count; } }

        public bool Has(string key)
        {
            lock (_lock) return _entries.ContainsKey(key) && File.Exists(PathFor(key));
        }

        public Entry? Get(string key)
        {
            lock (_lock) return _entries.TryGetValue(key, out var e) ? e : null;
        }

        public static string ComputeSha256(byte[] data) =>
            Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

        /// <summary>取得したデータを保存する。内容（ハッシュ）が変わったときだけ上書きし、true を返す。</summary>
        public bool SaveIfChanged(string key, byte[] data, long nowMs)
        {
            var path = PathFor(key);
            var sha = ComputeSha256(data);
            lock (_lock)
            {
                _entries.TryGetValue(key, out var e);
                bool same = e != null && e.Sha256 == sha && File.Exists(path);
                if (!same)
                {
                    var tmp = path + ".tmp";
                    File.WriteAllBytes(tmp, data);
                    File.Move(tmp, path, true);
                }
                e ??= new Entry { Key = key };
                e.Sha256 = sha;
                e.FetchedAt = nowMs;
                _entries[key] = e;
                SaveIndex();
                return !same;
            }
        }

        public void MarkPlayed(string key, long nowMs)
        {
            lock (_lock)
            {
                if (!_entries.TryGetValue(key, out var e)) return;
                e.LastPlayed = nowMs;
                SaveIndex();
            }
        }

        /// <summary>上限を超えた分を「最後に再生した日」が古い順に消す。消したキーを返す。</summary>
        public List<string> Trim(int maxCount = DefaultMaxCount)
        {
            var removed = new List<string>();
            lock (_lock)
            {
                if (_entries.Count <= maxCount) return removed;
                var victims = _entries.Values
                    .OrderBy(e => e.LastPlayed)
                    .ThenBy(e => e.FetchedAt)
                    .Take(_entries.Count - maxCount)
                    .Select(e => e.Key)
                    .ToList();
                foreach (var k in victims)
                {
                    TryDelete(PathFor(k));
                    _entries.Remove(k);
                    removed.Add(k);
                }
                SaveIndex();
            }
            return removed;
        }

        /// <summary>保存したプレイリストを全部消す（お気に入り・プレイヤー設定は別の場所なので残る）。</summary>
        public void ClearAll()
        {
            lock (_lock)
            {
                foreach (var f in Directory.GetFiles(_dir)) TryDelete(f);
                _entries.Clear();
                SaveIndex();
            }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        // 形式：key \t sha256 \t fetchedAt \t lastPlayed
        private void LoadIndex()
        {
            _entries.Clear();
            if (!File.Exists(_indexPath)) return;
            foreach (var line in File.ReadAllLines(_indexPath, Encoding.UTF8))
            {
                var p = line.Split('\t');
                if (p.Length < 4 || !CountryCatalog.IsValidKey(p[0])) continue;
                if (!File.Exists(Path.Combine(_dir, FileNameFor(p[0])))) continue;
                long.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var fetched);
                long.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var played);
                _entries[p[0]] = new Entry { Key = p[0], Sha256 = p[1], FetchedAt = fetched, LastPlayed = played };
            }
        }

        private void SaveIndex()
        {
            var sb = new StringBuilder();
            foreach (var e in _entries.Values)
                sb.Append(e.Key).Append('\t').Append(e.Sha256).Append('\t')
                  .Append(e.FetchedAt.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(e.LastPlayed.ToString(CultureInfo.InvariantCulture)).Append('\n');
            var tmp = _indexPath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
            File.Move(tmp, _indexPath, true);
        }
    }
}
