using System;
using System.Collections.Generic;

namespace BlockPet.Home
{
    public enum LinkKind { None, Camera, Photo, Invite }

    /// <summary>收到網址後 App 要做的事。</summary>
    public enum LinkAction { Ignore, WaitForLogin, OpenCamera, HomeWithCameraHint, RoomRing, OpenPhoto, Home, OpenInvite }

    public struct DeepLink
    {
        public LinkKind kind;
        public string room, photoId, code;
    }

    /// <summary>
    /// 點了打開 App 去哪裡（設計文件 5.30 ⑥，2026-12-11）：
    /// picpals://camera?room=&lt;營地 id&gt;、picpals://photo?room=&lt;營地 id&gt;&amp;id=&lt;照片檔名&gt;、picpals://invite?code=&lt;邀請碼&gt;。
    /// 營地 id 就是營地的邀請碼（建立營地時用同一串）。不是 picpals:// 的網址（例如 Google 登入的回呼）一律不處理。
    /// 例外：還沒登入 → 先登入；相機權限關掉 → 營地首頁＋提示；營地不在了 → 營地轉盤。
    /// </summary>
    public static class DeepLinkRules
    {
        public const string Scheme = "picpals";

        public static DeepLink Parse(string url)
        {
            var link = new DeepLink();
            if (string.IsNullOrWhiteSpace(url)) return link;
            url = url.Trim();
            int colon = url.IndexOf("://", StringComparison.Ordinal);
            if (colon <= 0 || !string.Equals(url.Substring(0, colon), Scheme, StringComparison.OrdinalIgnoreCase)) return link;

            string rest = url.Substring(colon + 3);
            string query = "";
            int q = rest.IndexOf('?');
            if (q >= 0) { query = rest.Substring(q + 1); rest = rest.Substring(0, q); }
            string host = rest.Trim('/').ToLowerInvariant();

            var args = ParseQuery(query);
            switch (host)
            {
                case "camera": link.kind = LinkKind.Camera; break;
                case "photo": link.kind = LinkKind.Photo; break;
                case "invite": link.kind = LinkKind.Invite; break;
                default: return new DeepLink();
            }
            link.room = Get(args, "room");
            link.photoId = Get(args, "id");
            string code = Get(args, "code");
            link.code = code != null ? code.Trim().ToUpperInvariant() : null;
            return link;
        }

        public static string CameraUrl(string room) => Scheme + "://camera?room=" + Uri.EscapeDataString(room ?? "");

        public static LinkAction Route(DeepLink link, bool signedIn, bool roomExists, bool cameraDenied)
        {
            if (link.kind == LinkKind.None) return LinkAction.Ignore;
            if (!signedIn) return LinkAction.WaitForLogin;
            if (link.kind == LinkKind.Invite)
                return string.IsNullOrEmpty(link.code) ? LinkAction.Ignore : LinkAction.OpenInvite;
            if (string.IsNullOrWhiteSpace(link.room) || !roomExists) return LinkAction.RoomRing;
            if (link.kind == LinkKind.Photo)
                return string.IsNullOrWhiteSpace(link.photoId) ? LinkAction.Home : LinkAction.OpenPhoto;
            return cameraDenied ? LinkAction.HomeWithCameraHint : LinkAction.OpenCamera;
        }

        static Dictionary<string, string> ParseQuery(string query)
        {
            var d = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(query)) return d;
            foreach (var part in query.Split('&'))
            {
                if (part.Length == 0) continue;
                int eq = part.IndexOf('=');
                string k = eq >= 0 ? part.Substring(0, eq) : part;
                string v = eq >= 0 ? part.Substring(eq + 1) : "";
                try { v = Uri.UnescapeDataString(v.Replace('+', ' ')); } catch { }
                d[k.ToLowerInvariant()] = v;
            }
            return d;
        }

        static string Get(Dictionary<string, string> d, string key) =>
            d.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? v : null;
    }
}
