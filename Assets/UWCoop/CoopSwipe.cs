using UnityEngine;
using UnityEngine.UI;

namespace UWCoop
{
    // THE TRILKHAI'S CLAWS (per user 2026-12-10: "an onscreen 'swiping' effect animation for the Trilkhai's attack ... Just
    // need an indicator that an attack executed"). They have no hand on screen, and neither game has a claw picture: three
    // tapering marks, drawn here in the game's colours and pixel size, rake across the view as the blow is let go.
    public class CoopSwipe : MonoBehaviour
    {
        private const int Width = 96;
        private const int Height = 72;
        private const int Frames = 7;
        private const float Seconds = 0.35f;

        // Over the classic screen, under the modern HUD's parts (UWUiSorting).
        private const int SortingOrder = 36;

        // Entries 146, 150 and 185 of the first game's palette 0.
        private static readonly Color32 Core = new Color32(220, 220, 220, 255);
        private static readonly Color32 Edge = new Color32(148, 148, 148, 255);
        private static readonly Color32 Rim = new Color32(128, 20, 16, 255);

        private static CoopSwipe msOOne;

        private RawImage mOImage;
        private Texture2D[] mOFrames;
        private float mfStarted;
        private bool mbMirror;

        // For the test: how often the claws were shown.
        public static int Played { get; private set; }

        public static bool IsShowing => msOOne != null && msOOne.mOImage.enabled;

        public static void Play()
        {
            if (msOOne == null)
            {
                GameObject lOHost = new GameObject("CoopSwipe");

                DontDestroyOnLoad(lOHost);
                msOOne = lOHost.AddComponent<CoopSwipe>();
                msOOne.fBuild();
            }

            msOOne.fStart();
        }

        private void fBuild()
        {
            Canvas lOCanvas = UWUiKit.CreateOverlayCanvas(transform, "Coop swipe", SortingOrder);
            GameObject lOObject = new GameObject("Claws", typeof(RectTransform), typeof(RawImage));

            lOObject.transform.SetParent(lOCanvas.transform, false);
            mOImage = lOObject.GetComponent<RawImage>();
            mOImage.raycastTarget = false;
            mOImage.enabled = false;

            RectTransform lORect = mOImage.rectTransform;

            lORect.anchorMin = lORect.anchorMax = Vector2.zero;
            lORect.pivot = new Vector2(0.5f, 0.5f);
            mOFrames = new Texture2D[Frames];

            // The marks run out fast, then their tails draw in after them.
            for (int liFrame = 0; liFrame < Frames; liFrame++)
                mOFrames[liFrame] = fDraw(Mathf.Min(1f, (liFrame + 1) / 3f), Mathf.Clamp01((liFrame - 2) / 5f));
        }

        private void fStart()
        {
            Camera lOCamera = Camera.main;

            if (lOCamera == null)
                return;

            // In the middle of the view, a game pixel as large as the original's on this screen.
            Rect lOView = lOCamera.pixelRect;
            float lfPixel = Mathf.Max(1f, Mathf.Round(Screen.height / 200f));
            RectTransform lORect = mOImage.rectTransform;

            lORect.sizeDelta = new Vector2(Width * lfPixel, Height * lfPixel);
            lORect.anchoredPosition = lOView.center;

            // Left and right paw in turn.
            mbMirror = !mbMirror;
            mOImage.uvRect = mbMirror ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f);
            mOImage.texture = mOFrames[0];
            mOImage.enabled = true;
            mfStarted = Time.unscaledTime;
            Played++;
        }

        private void Update()
        {
            if (mOImage == null || !mOImage.enabled)
                return;

            float lfAt = (Time.unscaledTime - mfStarted) / Seconds;

            if (lfAt >= 1f)
            {
                mOImage.enabled = false;

                return;
            }

            mOImage.texture = mOFrames[Mathf.Clamp((int)(lfAt * Frames), 0, Frames - 1)];
        }

        // The three marks between pfTail and pfHead of their way (0 the upper end, 1 the lower).
        private static Texture2D fDraw(float pfHead, float pfTail)
        {
            bool[] lbMark = new bool[Width * Height];

            for (int liClaw = -1; liClaw <= 1; liClaw++)
            {
                Vector2 lOShift = new Vector2(0.12f, -0.09f) * liClaw;
                Vector2 lOFrom = new Vector2(0.80f, liClaw == 0 ? 0.97f : 0.90f) + lOShift;
                Vector2 lOBend = new Vector2(0.68f, 0.44f) + lOShift;
                Vector2 lOTo = new Vector2(0.14f, liClaw == 0 ? 0.10f : 0.16f) + lOShift;

                for (int liStep = 0; liStep <= 240; liStep++)
                {
                    float lfT = liStep / 240f;

                    if (lfT < pfTail || lfT > pfHead)
                        continue;

                    Vector2 lOAt = ((1f - lfT) * (1f - lfT) * lOFrom) + (2f * (1f - lfT) * lfT * lOBend) + (lfT * lfT * lOTo);
                    float lfRadius = 0.4f + (1.9f * Mathf.Sin(Mathf.PI * lfT));

                    fDot(lbMark, lOAt.x * Width, lOAt.y * Height, lfRadius);
                }
            }

            Color32[] lOPixels = new Color32[Width * Height];

            for (int liY = 0; liY < Height; liY++)
            {
                for (int liX = 0; liX < Width; liX++)
                {
                    bool lbHere = lbMark[(liY * Width) + liX];
                    bool lbBorder = fMarked(lbMark, liX - 1, liY) != lbHere || fMarked(lbMark, liX + 1, liY) != lbHere
                        || fMarked(lbMark, liX, liY - 1) != lbHere || fMarked(lbMark, liX, liY + 1) != lbHere;

                    // Pale inside, grey at its sides, a thin red line around it.
                    if (lbHere)
                        lOPixels[(liY * Width) + liX] = lbBorder ? Edge : Core;
                    else if (lbBorder)
                        lOPixels[(liY * Width) + liX] = Rim;
                }
            }

            Texture2D lOPicture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "Coop swipe",
            };

            lOPicture.SetPixels32(lOPixels);
            lOPicture.Apply();

            return lOPicture;
        }

        private static void fDot(bool[] pbMark, float pfX, float pfY, float pfRadius)
        {
            for (int liY = (int)(pfY - pfRadius); liY <= (int)(pfY + pfRadius); liY++)
            {
                for (int liX = (int)(pfX - pfRadius); liX <= (int)(pfX + pfRadius); liX++)
                {
                    float lfAcross = liX + 0.5f - pfX;
                    float lfUp = liY + 0.5f - pfY;

                    if (liX >= 0 && liX < Width && liY >= 0 && liY < Height && (lfAcross * lfAcross) + (lfUp * lfUp) <= pfRadius * pfRadius)
                        pbMark[(liY * Width) + liX] = true;
                }
            }
        }

        private static bool fMarked(bool[] pbMark, int piX, int piY)
        {
            return piX >= 0 && piX < Width && piY >= 0 && piY < Height && pbMark[(piY * Width) + piX];
        }
    }
}
