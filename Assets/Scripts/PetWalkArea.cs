using UnityEngine;

/// <summary>
/// 寵物可以走的畫面範圍（2026-11-30 使用者決定）：不走到狀態欄、底部按鈕底下。
/// 狀態欄（TopBarView）和底部按鈕（HandController）每幀回報自己在螢幕上的邊（螢幕像素，y 向上）；
/// 沒顯示（例如佈置時收起來、不在首頁）就是 null，只看畫面邊緣。AIController.KeepOnScreen 用。
/// </summary>
public static class PetWalkArea
{
    /// <summary>狀態欄下緣（螢幕 y）；寵物頭頂不能超過。</summary>
    public static float? TopScreenY;
    /// <summary>底部按鈕上緣（螢幕 y）；寵物腳底不能低於。</summary>
    public static float? BottomScreenY;

    /// <summary>UI 方塊在螢幕上的最低和最高 y（像素）。</summary>
    public static bool ScreenYRange(RectTransform rt, out float minY, out float maxY)
    {
        minY = maxY = 0f;
        if (rt == null) return false;
        var canvas = rt.GetComponentInParent<Canvas>();
        if (canvas == null) return false;
        canvas = canvas.rootCanvas;
        var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var corners = new Vector3[4];
        rt.GetWorldCorners(corners);
        minY = float.MaxValue; maxY = float.MinValue;
        foreach (var c in corners)
        {
            float y = RectTransformUtility.WorldToScreenPoint(cam, c).y;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
        }
        return true;
    }
}
