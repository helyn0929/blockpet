#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using BlockPet.Data;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BlockPet.UI.Settings
{
    /// <summary>按住 seconds 秒觸發（設定頁版本號：開跑錯營地照片的檢查工具）。</summary>
    public class LongPressTrigger : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public float seconds = 2f;
        public Action onLongPress;
        float _downAt = -1f;

        public void OnPointerDown(PointerEventData e) => _downAt = Time.unscaledTime;
        public void OnPointerUp(PointerEventData e) => _downAt = -1f;
        public void OnPointerExit(PointerEventData e) => _downAt = -1f;

        void Update()
        {
            if (_downAt < 0f || Time.unscaledTime - _downAt < seconds) return;
            _downAt = -1f;
            onLongPress?.Invoke();
        }
    }

    /// <summary>
    /// 跑錯營地照片的檢查與清理（開發工具，2026-11-30；只編進 Development Build 和編輯器）：
    /// 設定頁按住版本號 2 秒打開。先「檢查」只列出筆數；使用者備份後再按「清除」。
    /// 清除只從目前營地的相簿清單拿掉，照片檔案不刪；清之前自動備份 save_{營地}.backup-日期.json。
    /// 一次處理目前所在的營地。介面用 IMGUI（開發工具，不做正式畫面）。
    /// </summary>
    public class WrongRoomPhotoTool : MonoBehaviour
    {
        static WrongRoomPhotoTool _open;

        WrongRoomReport _report;
        string _room, _status = "";
        int _records;
        bool _includeMine;
        Vector2 _scroll;

        public static void Open()
        {
            if (_open != null) return;
            _open = new GameObject("WrongRoomPhotoTool").AddComponent<WrongRoomPhotoTool>();
            _open.Check();
        }

        void OnDestroy() { if (_open == this) _open = null; }

        void Check()
        {
            var fb = FirebaseManager.Instance;
            _report = null;
            if (fb == null || string.IsNullOrEmpty(fb.RoomId)) { _status = "還沒進營地"; return; }
            if (!fb.RoomRecordsSettled) { _status = "營地照片紀錄還在同步（或還沒收到），等幾秒再按「重新檢查」"; return; }
            _report = fb.CheckWrongRoomPhotos(out _room, out _records);
            _status = "只檢查、還沒改任何東西。備份後再按清除。";
            Debug.Log($"[WrongRoomPhotos] 營地 {_room}：營地紀錄 {_records} 筆；跑錯（別人拍的）{_report.wrongRoom.Count}、" +
                      $"跑錯（自己拍的）{_report.wrongRoomMine.Count}、太舊無法確認 {_report.unknown.Count}");
            foreach (var f in _report.wrongRoom) Debug.Log("[WrongRoomPhotos] 別人拍的：" + f);
            foreach (var f in _report.wrongRoomMine) Debug.Log("[WrongRoomPhotos] 自己拍的：" + f);
        }

        void Clean()
        {
            if (_report == null || SaveManager.Instance == null) return;
            if (FirebaseManager.Instance == null || FirebaseManager.Instance.RoomId != _room) { _status = "營地換了，請重新檢查"; _report = null; return; }
            var files = new HashSet<string>(_report.wrongRoom);
            if (_includeMine) foreach (var f in _report.wrongRoomMine) files.Add(f);
            string backup = SaveManager.Instance.RemovePhotosFromCurrentRoom(files, out int removed);
            _status = backup != null ? $"已清除 {removed} 張。備份：{backup}" : "清除失敗，什麼都沒改（看 Console）";
            _report = null;
        }

        void OnGUI()
        {
            float k = Mathf.Max(1f, Screen.width / 420f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1f));
            float w = Screen.width / k - 20f, h = Screen.height / k - 80f;
            GUILayout.BeginArea(new Rect(10f, 40f, w, h), GUI.skin.box);
            GUILayout.Label("跑錯營地的照片（開發工具）");
            GUILayout.Label("營地：" + (FirebaseManager.Instance != null ? FirebaseManager.Instance.RoomId : "-"));
            GUILayout.Label(_status);
            if (_report != null)
            {
                GUILayout.Label($"營地紀錄 {_records} 筆（最新 200 筆以內）");
                GUILayout.Label($"別人拍的、跑錯營地：{_report.wrongRoom.Count} 張（會清）");
                GUILayout.Label($"自己拍的、紀錄裡沒有：{_report.wrongRoomMine.Count} 張（可能是上傳失敗，預設不清）");
                GUILayout.Label($"比最舊紀錄還舊、無法確認：{_report.unknown.Count} 張（不清）");
                _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(Mathf.Max(80f, h - 360f)));
                foreach (var f in _report.wrongRoom) GUILayout.Label("別人：" + f);
                foreach (var f in _report.wrongRoomMine) GUILayout.Label("自己：" + f);
                GUILayout.EndScrollView();
                _includeMine = GUILayout.Toggle(_includeMine, "自己拍的也一起清");
                int n = _report.wrongRoom.Count + (_includeMine ? _report.wrongRoomMine.Count : 0);
                GUI.enabled = n > 0;
                if (GUILayout.Button($"清除 {n} 張（會先自動備份存檔）", GUILayout.Height(44f))) Clean();
                GUI.enabled = true;
            }
            if (GUILayout.Button("重新檢查", GUILayout.Height(40f))) Check();
            if (GUILayout.Button("關閉", GUILayout.Height(40f))) Destroy(gameObject);
            GUILayout.EndArea();
        }
    }
}
#endif
