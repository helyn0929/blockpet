using System;
using System.Collections.Generic;
using System.Globalization;

namespace BlockPet.Outfit
{
    /// <summary>
    /// 一件穿搭戴在某個品種身上的位置（以寵物圖 1024×1024 的比例，0～1，原點左上；穿搭以「中心點」對位）。
    /// rot：正數＝順時針（設計稿寫法；Unity 的 Z 軸要變號，見 <see cref="OutfitAnchors.UnityZ"/>）。
    /// flip：穿搭圖自己左右鏡像。
    /// </summary>
    public struct OutfitAnchor
    {
        public float cx, cy, w, rot;
        public bool flip;
    }

    /// <summary>
    /// 穿搭位置表（2026-12-10）：依「品項＋品種」查位置，資料在 Resources/Shop/outfit_anchors.json，
    /// 格式 { "outfit_santa": { "cat": {cx,cy,w,rot,flip}, "dog": {...}, "fish": {...} } }。之後加新帽子、新品種只要加資料。
    /// 品項有資料、但查不到這個品種 → 先用狗的位置（呼叫端印警告）；品項完全沒資料 → 呼叫端用舊的部位位置（使用者決定）。
    /// </summary>
    public static class OutfitAnchors
    {
        public const string Dog = "dog";

        public enum Lookup { Found, FellBackToDog, NoData }

        public static Dictionary<string, Dictionary<string, OutfitAnchor>> Parse(string json)
        {
            var table = new Dictionary<string, Dictionary<string, OutfitAnchor>>();
            if (string.IsNullOrEmpty(json)) return table;
            object root;
            try { root = new MiniParser(json).Value(); }
            catch (FormatException) { return table; }
            if (!(root is Dictionary<string, object> items)) return table;
            foreach (var item in items)
            {
                if (item.Key.StartsWith("_") || !(item.Value is Dictionary<string, object> breeds)) continue; // "_note" 之類跳過
                var map = new Dictionary<string, OutfitAnchor>();
                foreach (var b in breeds)
                {
                    if (!(b.Value is Dictionary<string, object> f)) continue;
                    map[b.Key] = new OutfitAnchor
                    {
                        cx = Num(f, "cx", 0.5f),
                        cy = Num(f, "cy", 0.5f),
                        w = Num(f, "w", 0.4f),
                        rot = Num(f, "rot", 0f),
                        flip = f.TryGetValue("flip", out var fl) && fl is bool bv && bv,
                    };
                }
                table[item.Key] = map;
            }
            return table;
        }

        public static Lookup Find(Dictionary<string, Dictionary<string, OutfitAnchor>> table, string itemId, string breedKey, out OutfitAnchor anchor)
        {
            anchor = default;
            if (table == null || itemId == null || !table.TryGetValue(itemId, out var map) || map.Count == 0) return Lookup.NoData;
            if (breedKey != null && map.TryGetValue(breedKey, out anchor)) return Lookup.Found;
            if (map.TryGetValue(Dog, out anchor)) return Lookup.FellBackToDog;
            return Lookup.NoData;
        }

        /// <summary>寵物在營地轉身（整隻左右翻面）：中心 x 變成 1 − x、旋轉角度變號、穿搭鏡像再反一次。</summary>
        public static OutfitAnchor Mirror(OutfitAnchor a) =>
            new OutfitAnchor { cx = 1f - a.cx, cy = a.cy, w = a.w, rot = -a.rot, flip = !a.flip };

        /// <summary>設計稿的角度（正＝順時針）→ Unity 的 rotation.z（正＝逆時針）。</summary>
        public static float UnityZ(float rot) => -rot;

        /// <summary>穿搭的高：寬 × 圖的高寬比（例 聖誕帽 1110/1427）。</summary>
        public static float HeightFor(float width, float imageW, float imageH) => imageW > 0f ? width * imageH / imageW : width;

        static float Num(Dictionary<string, object> f, string key, float fallback) =>
            f.TryGetValue(key, out var v) && v is double d ? (float)d : fallback;

        /// <summary>只解析這個設定檔用得到的 JSON（物件、陣列、數字、字串、true／false／null）。JsonUtility 讀不了「鍵是名字」的物件。</summary>
        sealed class MiniParser
        {
            readonly string _s;
            int _i;

            public MiniParser(string s) { _s = s; }

            public object Value()
            {
                Skip();
                if (_i >= _s.Length) throw new FormatException();
                char c = _s[_i];
                if (c == '{') return Obj();
                if (c == '[') return Arr();
                if (c == '"') return Str();
                if (Match("true")) return true;
                if (Match("false")) return false;
                if (Match("null")) return null;
                return Number();
            }

            Dictionary<string, object> Obj()
            {
                var d = new Dictionary<string, object>();
                _i++;
                Skip();
                if (Peek('}')) { _i++; return d; }
                while (true)
                {
                    Skip();
                    string k = Str();
                    Skip();
                    Expect(':');
                    d[k] = Value();
                    Skip();
                    if (Peek(',')) { _i++; continue; }
                    Expect('}');
                    return d;
                }
            }

            List<object> Arr()
            {
                var l = new List<object>();
                _i++;
                Skip();
                if (Peek(']')) { _i++; return l; }
                while (true)
                {
                    l.Add(Value());
                    Skip();
                    if (Peek(',')) { _i++; continue; }
                    Expect(']');
                    return l;
                }
            }

            string Str()
            {
                Expect('"');
                var sb = new System.Text.StringBuilder();
                while (_i < _s.Length && _s[_i] != '"')
                {
                    char c = _s[_i++];
                    if (c == '\\' && _i < _s.Length)
                    {
                        char e = _s[_i++];
                        if (e == 'u' && _i + 4 <= _s.Length) { sb.Append((char)Convert.ToInt32(_s.Substring(_i, 4), 16)); _i += 4; }
                        else sb.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e);
                    }
                    else sb.Append(c);
                }
                Expect('"');
                return sb.ToString();
            }

            double Number()
            {
                int start = _i;
                while (_i < _s.Length && "+-0123456789.eE".IndexOf(_s[_i]) >= 0) _i++;
                if (_i == start) throw new FormatException();
                return double.Parse(_s.Substring(start, _i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            bool Match(string word)
            {
                if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0) return false;
                _i += word.Length;
                return true;
            }

            bool Peek(char c) => _i < _s.Length && _s[_i] == c;

            void Expect(char c)
            {
                if (!Peek(c)) throw new FormatException();
                _i++;
            }

            void Skip()
            {
                while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++;
            }
        }
    }
}
