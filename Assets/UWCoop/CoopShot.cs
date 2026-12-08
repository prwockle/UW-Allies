using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace UWCoop
{
    // The test runs' screenshots. With a window: the game's own picture (ScreenCapture). Without one (-batchmode, the
    // test copies that take no focus from the user's desktop, per user 2026-12-08) there is no screen to read, so the
    // picture is drawn here: the cameras that draw on the screen into one texture of the screen's size, deepest
    // first; every top canvas of the interface (all are screen overlays) into a second, cleared to nothing, through a
    // camera of its own far below the world; the second laid over the first, saved as PNG. Not drawn: whatever the
    // render pipeline adds after the cameras on the real screen only (the screen itself does not exist).
    //
    // A window's shot is the frame's end picture, after every script has run; a shot without one waits for the next
    // frame (Flush) for the same reason - a screen opened this frame is fitted to the window only after (the 4:3 pixels,
    // UWPixelAspectFrame). pbNow draws at once: for a screen that is gone by the next frame (the character creation of a
    // test, which answers every question in one frame).
    public static class CoopShot
    {
        private static readonly List<string> msWaiting = new List<string>();
        private static int miWaitingFrame;

        public static void Take(string psPath, bool pbNow = false)
        {
            string lsDirectory = Path.GetDirectoryName(psPath);

            if (!string.IsNullOrEmpty(lsDirectory))
                Directory.CreateDirectory(lsDirectory);

            if (!Application.isBatchMode)
            {
                ScreenCapture.CaptureScreenshot(psPath);

                return;
            }

            if (!pbNow)
            {
                msWaiting.Add(psPath);
                miWaitingFrame = Time.frameCount;

                return;
            }

            fFitNow();
            fDrawInto(psPath);
        }

        // What the classic screens' fitting does on its own a frame later (UWFitCanvas, the scaler, UWPixelAspectFrame),
        // done now for a screen opened this frame.
        private static void fFitNow()
        {
            foreach (UWFitCanvas lOFit in Object.FindObjectsByType<UWFitCanvas>(FindObjectsInactive.Exclude))
            {
                UnityEngine.UI.CanvasScaler lOScaler = lOFit.GetComponent<UnityEngine.UI.CanvasScaler>();

                UWUiFit.Apply(lOScaler);

                // Its OnEnable works the scale out at once.
                lOScaler.enabled = false;
                lOScaler.enabled = true;
            }

            foreach (UWPixelAspectFrame lOFrame in Object.FindObjectsByType<UWPixelAspectFrame>(FindObjectsInactive.Exclude))
                lOFrame.transform.localScale = new Vector3(UWClassicScreen.HorizontalPixelFactor, 1f, 1f);
        }

        // Once a frame (CoopTest.Update, first thing): the shots asked for in an earlier frame.
        public static void Flush()
        {
            if (msWaiting.Count == 0 || Time.frameCount <= miWaitingFrame)
                return;

            foreach (string lsPath in msWaiting)
                fDrawInto(lsPath);

            msWaiting.Clear();
        }

        private static void fDrawInto(string psPath)
        {
            try
            {
                Texture2D lOPicture = fDraw(Screen.width, Screen.height);

                File.WriteAllBytes(psPath, lOPicture.EncodeToPNG());
                Object.Destroy(lOPicture);
            }
            catch (System.Exception lOError)
            {
                Debug.LogWarning("[Coop] the shot without a window failed: " + lOError.Message);
            }
        }

        private static Texture2D fDraw(int piWidth, int piHeight)
        {
            RenderTexture lOWorld = RenderTexture.GetTemporary(piWidth, piHeight, 24, RenderTextureFormat.ARGB32);
            RenderTexture lOUi = RenderTexture.GetTemporary(piWidth, piHeight, 24, RenderTextureFormat.ARGB32);

            try
            {
                fClear(lOWorld, Color.black);
                fDrawCameras(lOWorld);
                fClear(lOUi, Color.clear);
                fDrawCanvases(lOUi);

                Texture2D lOWorldPicture = fRead(lOWorld);
                Texture2D lOUiPicture = fRead(lOUi);
                Color32[] lOBelow = lOWorldPicture.GetPixels32();
                Color32[] lOAbove = lOUiPicture.GetPixels32();

                // The interface's shaders blend their colour by its alpha into a cleared texture, so its colour
                // arrives weighted already: below * (1 - alpha) + above.
                for (int liAt = 0; liAt < lOBelow.Length; liAt++)
                {
                    Color32 lOUp = lOAbove[liAt];

                    if (lOUp.a == 0)
                        continue;

                    Color32 lODown = lOBelow[liAt];
                    int liKeep = 255 - lOUp.a;

                    lOBelow[liAt] = new Color32(
                        (byte)Mathf.Min(255, lOUp.r + (lODown.r * liKeep / 255)),
                        (byte)Mathf.Min(255, lOUp.g + (lODown.g * liKeep / 255)),
                        (byte)Mathf.Min(255, lOUp.b + (lODown.b * liKeep / 255)),
                        255);
                }

                lOWorldPicture.SetPixels32(lOBelow);
                Object.Destroy(lOUiPicture);

                return lOWorldPicture;
            }
            finally
            {
                RenderTexture.ReleaseTemporary(lOWorld);
                RenderTexture.ReleaseTemporary(lOUi);
            }
        }

        private static void fDrawCameras(RenderTexture pOTarget)
        {
            List<Camera> lOCameras = new List<Camera>();

            foreach (Camera lOCamera in Camera.allCameras)
            {
                // An overlay camera is drawn with its base camera's stack.
                UniversalAdditionalCameraData lOData = lOCamera.GetComponent<UniversalAdditionalCameraData>();

                if (lOCamera.targetTexture == null && (lOData == null || lOData.renderType == CameraRenderType.Base))
                    lOCameras.Add(lOCamera);
            }

            lOCameras.Sort((pOA, pOB) => pOA.depth.CompareTo(pOB.depth));

            foreach (Camera lOCamera in lOCameras)
            {
                lOCamera.targetTexture = pOTarget;
                lOCamera.Render();
                lOCamera.targetTexture = null;
            }
        }

        private static void fDrawCanvases(RenderTexture pOTarget)
        {
            List<Canvas> lOCanvases = new List<Canvas>();
            int liLayers = 0;

            foreach (Canvas lOCanvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
            {
                if (lOCanvas.isRootCanvas && lOCanvas.enabled && lOCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    lOCanvases.Add(lOCanvas);
                    liLayers |= 1 << lOCanvas.gameObject.layer;
                }
            }

            if (lOCanvases.Count == 0)
                return;

            // Far below every level, so the world is not in its sight.
            GameObject lOHolder = new GameObject("CoopShotInterface");
            lOHolder.transform.position = new Vector3(0f, -100000f, 0f);

            Camera lOEye = lOHolder.AddComponent<Camera>();
            lOEye.enabled = false;
            lOEye.clearFlags = CameraClearFlags.Nothing;
            lOEye.cullingMask = liLayers;
            lOEye.nearClipPlane = 0.01f;
            lOEye.farClipPlane = 10f;
            lOEye.orthographic = true;
            lOEye.targetTexture = pOTarget;

            try
            {
                foreach (Canvas lOCanvas in lOCanvases)
                {
                    lOCanvas.renderMode = RenderMode.ScreenSpaceCamera;
                    lOCanvas.worldCamera = lOEye;
                    lOCanvas.planeDistance = 1f;
                }

                Canvas.ForceUpdateCanvases();
                lOEye.Render();
            }
            finally
            {
                foreach (Canvas lOCanvas in lOCanvases)
                {
                    if (lOCanvas == null)
                        continue;

                    lOCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    lOCanvas.worldCamera = null;
                }

                lOEye.targetTexture = null;
                Object.Destroy(lOHolder);
            }
        }

        private static void fClear(RenderTexture pOTarget, Color pOColour)
        {
            RenderTexture lOBefore = RenderTexture.active;

            RenderTexture.active = pOTarget;
            GL.Clear(true, true, pOColour);
            RenderTexture.active = lOBefore;
        }

        private static Texture2D fRead(RenderTexture pOSource)
        {
            RenderTexture lOBefore = RenderTexture.active;
            Texture2D lOPicture = new Texture2D(pOSource.width, pOSource.height, TextureFormat.RGBA32, false);

            RenderTexture.active = pOSource;
            lOPicture.ReadPixels(new Rect(0, 0, pOSource.width, pOSource.height), 0, 0);
            lOPicture.Apply(false);
            RenderTexture.active = lOBefore;

            return lOPicture;
        }
    }
}
