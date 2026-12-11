using UnityEngine;
using UnityEngine.UI;

// Co-op: every pixel of the game's font the same size on screen. UWUiFonts builds the font with a whole number of
// canvas units per font pixel; on a canvas scaled by a fraction (the port's windows are scaled by the window's
// height / 720) that is no longer a whole number of screen pixels, so the text is drawn a little smaller, at the
// whole number below, from the point its alignment holds it by.
[RequireComponent(typeof(Text))]
public class UWFontPixels : BaseMeshEffect
{
    private Text mOText;

    public static void Add(Text pOText)
    {
        if (UWPerfectPixels.Active && pOText != null && pOText.GetComponent<UWFontPixels>() == null)
            pOText.gameObject.AddComponent<UWFontPixels>();
    }

    public override void ModifyMesh(VertexHelper pOHelper)
    {
        if (!IsActive() || pOHelper.currentVertCount == 0)
            return;

        if (mOText == null)
            mOText = GetComponent<Text>();

        if (mOText == null || mOText.canvas == null || !UWUiFonts.TryGetPixelSize(mOText.font, out int liSize))
            return;

        float lfPixel = liSize * mOText.canvas.rootCanvas.scaleFactor;
        float lfWhole = Mathf.Max(1f, Mathf.Floor(lfPixel + 0.001f));

        if (lfPixel <= 0f || Mathf.Abs(lfPixel - lfWhole) < 0.001f)
            return;

        float lfShrink = lfWhole / lfPixel;
        Rect lORect = mOText.rectTransform.rect;
        int liColumn = (int)mOText.alignment % 3;
        int liRow = (int)mOText.alignment / 3;
        float lfX = liColumn == 0 ? lORect.xMin : liColumn == 1 ? lORect.center.x : lORect.xMax;
        float lfY = liRow == 0 ? lORect.yMax : liRow == 1 ? lORect.center.y : lORect.yMin;
        UIVertex lOVertex = new UIVertex();

        for (int liAt = 0; liAt < pOHelper.currentVertCount; liAt++)
        {
            pOHelper.PopulateUIVertex(ref lOVertex, liAt);
            lOVertex.position.x = lfX + ((lOVertex.position.x - lfX) * lfShrink);
            lOVertex.position.y = lfY + ((lOVertex.position.y - lfY) * lfShrink);
            pOHelper.SetUIVertex(lOVertex, liAt);
        }
    }
}
