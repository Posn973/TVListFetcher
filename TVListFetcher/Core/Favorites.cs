using System.Collections.Generic;
using System.Linq;

namespace TVListFetcher.Core
{
    /// <summary>お気に入りの国（キー）を登録順で持つ。保存は改行区切りの文字列。</summary>
    public sealed class Favorites
    {
        private readonly List<string> _keys = new();

        public IReadOnlyList<string> Keys => _keys;

        public static Favorites Deserialize(string? text)
        {
            var f = new Favorites();
            if (string.IsNullOrEmpty(text)) return f;
            foreach (var k in text.Split('\n').Select(s => s.Trim()))
                if (CountryCatalog.IsValidKey(k) && !f._keys.Contains(k)) f._keys.Add(k);
            return f;
        }

        public string Serialize() => string.Join("\n", _keys);

        public bool Contains(string key) => _keys.Contains(key);

        /// <summary>登録・解除を切り替える。登録したら true。</summary>
        public bool Toggle(string key)
        {
            if (_keys.Remove(key)) return false;
            _keys.Add(key);
            return true;
        }

        public void Remove(string key) => _keys.Remove(key);
    }
}
