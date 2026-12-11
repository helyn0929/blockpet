#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UIElements;

/// <summary>
/// 暫時的診斷工具（2026-12-10）：Game 畫面點不動時，點一下就把滑鼠下面擋著的東西印到 Console。
/// 只在 Editor 有作用；查完原因就刪掉這個檔案。
/// </summary>
public class ClickProbe : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("ClickProbe (暫時)");
        DontDestroyOnLoad(go);
        go.AddComponent<ClickProbe>();
    }

    int _beats;

    void Start()
    {
        InvokeRepeating(nameof(Heartbeat), 3f, 5f);
    }

    void Heartbeat()
    {
        if (++_beats > 6) { CancelInvoke(nameof(Heartbeat)); return; }
        var es = EventSystem.current;
        Debug.Log($"[ClickProbe] 心跳 {_beats}：timeScale={Time.timeScale} 滑鼠={Input.mousePosition} " +
                  $"EventSystem={(es != null ? es.name + (es.isActiveAndEnabled ? "" : "(關著)") : "沒有")} " +
                  $"InputModule={(es != null && es.currentInputModule != null ? es.currentInputModule.GetType().Name : "沒有")} " +
                  $"EventSystem 數量={FindObjectsOfType<EventSystem>().Length} " +
                  $"導覽={(BlockPet.UI.Onboarding.OnboardingFlow.Instance != null ? "有" : "沒有")}");
    }

    void Update()
    {
        if (!Input.GetMouseButtonDown(0)) return;
        var sb = new StringBuilder();
        Vector2 pos = Input.mousePosition;
        sb.Append($"[ClickProbe] 點擊 {pos}\n");

        var es = EventSystem.current;
        if (es == null) sb.Append("  EventSystem：沒有！\n");
        else
        {
            sb.Append($"  EventSystem={es.name} InputModule={(es.currentInputModule != null ? es.currentInputModule.GetType().Name : "沒有")}\n");
            var hits = new List<RaycastResult>();
            es.RaycastAll(new PointerEventData(es) { position = pos }, hits);
            sb.Append($"  uGUI 打到 {hits.Count} 個（第一個＝最上層）：\n");
            for (int i = 0; i < hits.Count && i < 6; i++)
            {
                var h = hits[i];
                sb.Append($"   {i}. {Path(h.gameObject.transform)}  [Canvas 排序 {h.sortingOrder}，{h.module?.GetType().Name}]\n");
            }
        }

        foreach (var doc in FindObjectsOfType<UIDocument>())
        {
            var panel = doc.rootVisualElement?.panel;
            if (panel == null) continue;
            var p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(pos.x, Screen.height - pos.y));
            var picked = panel.Pick(p);
            if (picked != null)
                sb.Append($"  UI Toolkit 擋住：{Path(doc.transform)} → 元素 '{picked.name}' ({picked.GetType().Name})\n");
        }
        Debug.Log(sb.ToString());
    }

    static string Path(Transform t)
    {
        var s = t.name;
        for (var p = t.parent; p != null; p = p.parent) s = p.name + "/" + s;
        return s;
    }
}
#endif
