using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UWDataImport.UWData;

// Plays the ambient beds (UWAmbientBeds) of the player's place: the bed of the zone or the level this player stands in, crossfaded as
// they walk from one to the next, and the loops of the nearest water and lava, sounding from their squares. One AudioSource a bed; each
// file is read in the background and kept compressed (as UWMusicRecordingPlayer does), so a level change does not stall a frame. Nothing
// here is sent to the other player: each machine hears its own player's place.
public sealed class UWAmbientBedPlayer : MonoBehaviour
{
    // The nearest water or lava counts within this many squares.
    private const int LoopReach = 5;
    private const float LoopCheckSeconds = 0.2f;
    private const float RebuildSeconds = 5f;
    private const float KeepSeconds = 60f;

    public static UWAmbientBedPlayer Instance { get; private set; }

    private sealed class Bed
    {
        public string Key;
        public string Name;
        public string Path;
        public bool Positional;
        public AudioSource Source;
        public AudioClip Clip;
        public bool Loading;
        public bool Failed;
        public float Gain;
        public bool Wanted;
        public float Volume = 1f;
        public Vector3 At;
        public float UnusedSince;
    }

    private readonly Dictionary<string, Bed> mOBeds = new Dictionary<string, Bed>();
    private readonly List<string> msGone = new List<string>();

    private UWAmbientBeds.Folders mOFolders;
    private float mfNextPoll;
    private float mfNextLoops;
    private float mfLastRun = -1f;
    private bool mbIn;

    private Vector3 mOWater;
    private bool mbWater;
    private Vector3 mOLava;
    private bool mbLava;

    // For the tests: where the player stands in the beds' terms, and how many beds have played.
    public int LevelNow { get; private set; }

    public int TileX { get; private set; }

    public int TileY { get; private set; }

    // The beds' folders are listed again at the next frame (a file was put in).
    public void Rescan()
    {
        mOFolders = null;
    }

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        foreach (Bed lOBed in mOBeds.Values)
            fFree(lOBed);

        mOBeds.Clear();
    }

    private void Update()
    {
        float lfNow = Time.unscaledTime;

        if (!mbIn && lfNow < mfNextPoll)
            return;

        mfNextPoll = lfNow + 0.25f;

        UWLevelLoader lOLoader = UWScene.LevelLoader;
        Camera lOCamera = Camera.main;
        bool lbIn = UWAmbientBeds.Enabled && lOLoader != null && lOLoader.CurrentLevel != null && lOCamera != null;

        mbIn = lbIn || mOBeds.Count > 0;

        foreach (Bed lOBed in mOBeds.Values)
            lOBed.Wanted = false;

        if (lbIn)
        {
            fWant(lOLoader, lOCamera, lfNow);
        }
        else
        {
            LevelNow = 0;
        }

        fRun(lfNow);
    }

    // What this player's place asks for now.
    private void fWant(UWLevelLoader pOLoader, Camera pOCamera, float pfNow)
    {
        string lsGame = UWMods.GameId(UnderworldRevisited.UWSettings.Game);

        if (mOFolders == null || mOFolders.Game != lsGame || pfNow - mOFolders.Built > RebuildSeconds)
            mOFolders = new UWAmbientBeds.Folders(lsGame);

        if (mOFolders.Count == 0)
            return;

        Vector3 lOAt = pOCamera.transform.position;
        UWTilePos lOTile = UWTileQueries.WorldToTile(lOAt.x, lOAt.z);
        int liLevel = pOLoader.CurrentLevelIndex + 1;

        LevelNow = liLevel;
        TileX = lOTile.X;
        TileY = lOTile.Y;

        UWAmbientBeds.Pick lOPick = mOFolders.ForZone(liLevel, lOTile.X, lOTile.Y);

        if (!lOPick.Found)
            lOPick = mOFolders.ForLevel(liLevel);

        if (lOPick.Found)
            fAsk("bed:" + lOPick.Path, lOPick, false, Vector3.zero);

        if (pfNow >= mfNextLoops)
        {
            mfNextLoops = pfNow + LoopCheckSeconds;
            mbWater = Nearest(pOLoader, lOTile, pOCamera.transform.position.y, false, out mOWater);
            mbLava = Nearest(pOLoader, lOTile, pOCamera.transform.position.y, true, out mOLava);
        }

        if (mbWater)
        {
            UWAmbientBeds.Pick lOWater = mOFolders.Loop(false);

            if (lOWater.Found)
                fAsk("water:" + lOWater.Path, lOWater, true, mOWater);
        }

        if (mbLava)
        {
            UWAmbientBeds.Pick lOLava = mOFolders.Loop(true);

            if (lOLava.Found)
                fAsk("lava:" + lOLava.Path, lOLava, true, mOLava);
        }
    }

    // The nearest square within reach that holds water (or lava) and is not rock, by its middle; false when none.
    public static bool Nearest(UWLevelLoader pOLoader, UWTilePos pOFrom, float pfHeight, bool pbLava, out Vector3 pOAt)
    {
        pOAt = Vector3.zero;

        UWLevel lOLevel = pOLoader.CurrentLevel;
        int liBest = int.MaxValue;
        int liBestX = 0;
        int liBestY = 0;

        for (int liY = Mathf.Max(0, pOFrom.Y - LoopReach); liY <= Mathf.Min(UWWorldScale.TilesPerAxis - 1, pOFrom.Y + LoopReach); liY++)
        {
            for (int liX = Mathf.Max(0, pOFrom.X - LoopReach); liX <= Mathf.Min(UWWorldScale.TilesPerAxis - 1, pOFrom.X + LoopReach); liX++)
            {
                int liApart = ((liX - pOFrom.X) * (liX - pOFrom.X)) + ((liY - pOFrom.Y) * (liY - pOFrom.Y));

                if (liApart >= liBest || liApart > LoopReach * LoopReach)
                    continue;

                UWTile lOTile = lOLevel.GetTile(liX, liY);

                if (lOTile == null || lOTile.TileType == UWTile.TileTypeEnum.solid || !(pbLava ? pOLoader.IsLavaTile(lOTile) : pOLoader.IsWaterTile(lOTile)))
                    continue;

                liBest = liApart;
                liBestX = liX;
                liBestY = liY;
            }
        }

        if (liBest == int.MaxValue)
            return false;

        pOAt = new Vector3(UWUnits.TileCentreToWorldAxis(liBestX), pfHeight, UWUnits.TileCentreToWorldAxis(liBestY));

        return true;
    }

    private void fAsk(string psKey, UWAmbientBeds.Pick pOPick, bool pbPositional, Vector3 pOAt)
    {
        if (!mOBeds.TryGetValue(psKey, out Bed lOBed))
        {
            lOBed = new Bed { Key = psKey, Name = System.IO.Path.GetFileName(pOPick.Path), Path = pOPick.Path, Positional = pbPositional };
            lOBed.Source = gameObject.AddComponent<AudioSource>();
            lOBed.Source.playOnAwake = false;
            lOBed.Source.loop = true;
            lOBed.Source.spatialBlend = pbPositional ? 1f : 0f;
            lOBed.Source.rolloffMode = AudioRolloffMode.Linear;
            lOBed.Source.minDistance = UWWorldScale.TileSize;
            lOBed.Source.maxDistance = UWWorldScale.TileSize * (LoopReach + 1);
            lOBed.Source.dopplerLevel = 0f;
            lOBed.Source.volume = 0f;
            mOBeds[psKey] = lOBed;
            UWAmbientBeds.Started++;
            Debug.Log("[Ambient] at " + Time.unscaledTime.ToString("F1") + " s: bed " + lOBed.Name + " (" + pOPick.Name + ")" + (pbPositional ? " as a loop from its square" : "") + " asked for");
            StartCoroutine(fLoad(lOBed));
        }

        lOBed.Wanted = true;
        lOBed.Volume = Mathf.Max(0f, pOPick.Volume) * (mOFolders != null ? mOFolders.Volume : 1f);
        lOBed.UnusedSince = Time.unscaledTime;

        if (pbPositional)
        {
            lOBed.At = pOAt;
            lOBed.Source.transform.position = pOAt;
        }
    }

    // The gains: toward 1 for a bed asked for, toward 0 for the rest, over the fade; the sources playing only while they have any.
    private void fRun(float pfNow)
    {
        float lfFade = mOFolders != null ? mOFolders.FadeSeconds : 2.5f;
        float lfMaster = UWAmbientBeds.Master;
        // By the clock, not the frame: the first seconds of a level are a few slow frames, and a fade is over in its seconds either way.
        float lfReal = Time.realtimeSinceStartup;
        float lfStep = (mfLastRun < 0f ? 0f : Mathf.Clamp(lfReal - mfLastRun, 0f, 1f)) / Mathf.Max(0.05f, lfFade);

        mfLastRun = lfReal;

        msGone.Clear();

        foreach (Bed lOBed in mOBeds.Values)
        {
            float lfTarget = lOBed.Wanted && !lOBed.Failed ? 1f : 0f;

            lOBed.Gain = Mathf.MoveTowards(lOBed.Gain, lfTarget, lfStep);
            lOBed.Source.volume = lOBed.Gain * lOBed.Volume * lfMaster;

            if (lOBed.Source.clip != null)
            {
                if (lOBed.Gain > 0f && !lOBed.Source.isPlaying)
                    lOBed.Source.Play();
                else if (lOBed.Gain <= 0f && lOBed.Source.isPlaying)
                    lOBed.Source.Stop();
            }

            if (!lOBed.Wanted && lOBed.Gain <= 0f && !lOBed.Loading && pfNow - lOBed.UnusedSince > KeepSeconds)
                msGone.Add(lOBed.Key);
        }

        foreach (string lsKey in msGone)
        {
            fFree(mOBeds[lsKey]);
            mOBeds.Remove(lsKey);
        }
    }

    private IEnumerator fLoad(Bed pOBed)
    {
        pOBed.Loading = true;

        AudioType leType = pOBed.Path.EndsWith(".wav", System.StringComparison.OrdinalIgnoreCase) ? AudioType.WAV : AudioType.OGGVORBIS;

        using (UnityWebRequest lORequest = UnityWebRequestMultimedia.GetAudioClip(new System.Uri(pOBed.Path).AbsoluteUri, leType))
        {
            ((DownloadHandlerAudioClip)lORequest.downloadHandler).compressed = true;

            yield return lORequest.SendWebRequest();

            pOBed.Loading = false;

            if (pOBed.Source == null)
                yield break;

            if (lORequest.result != UnityWebRequest.Result.Success)
            {
                pOBed.Failed = true;
                Debug.LogWarning("[Ambient] " + pOBed.Path + " not read: " + lORequest.error);

                yield break;
            }

            AudioClip lOClip = DownloadHandlerAudioClip.GetContent(lORequest);

            if (lOClip == null || lOClip.length <= 0f)
            {
                pOBed.Failed = true;
                Debug.LogWarning("[Ambient] " + pOBed.Path + " holds no sound Unity can play.");

                if (lOClip != null)
                    Destroy(lOClip);

                yield break;
            }

            pOBed.Clip = lOClip;
            pOBed.Source.clip = lOClip;
            Debug.Log("[Ambient] bed " + pOBed.Name + " read: " + lOClip.length.ToString("F1") + " s");
        }
    }

    private static void fFree(Bed pOBed)
    {
        if (pOBed.Source != null)
        {
            pOBed.Source.Stop();
            pOBed.Source.clip = null;
            Destroy(pOBed.Source);
        }

        if (pOBed.Clip != null)
            Destroy(pOBed.Clip);
    }

    // What plays now, one line (the tests log it): each bed's name, gain, whether it plays, and whether it is read.
    public string Describe()
    {
        StringBuilder lOText = new StringBuilder();

        lOText.Append("level ").Append(LevelNow).Append(" square ").Append(TileX).Append('/').Append(TileY).Append(": ");

        foreach (Bed lOBed in mOBeds.Values)
        {
            lOText.Append(lOBed.Name).Append(lOBed.Positional ? " (loop)" : string.Empty).Append(" gain ").Append(lOBed.Gain.ToString("F2")).Append(" wanted ").Append(lOBed.Wanted)
                .Append(" read ").Append(lOBed.Clip != null).Append(" playing ").Append(lOBed.Source != null && lOBed.Source.isPlaying).Append("; ");
        }

        return lOText.ToString();
    }

    // Whether a bed of this file name is playing with at least this gain (the tests).
    public bool IsPlaying(string psFile, float pfGain)
    {
        foreach (Bed lOBed in mOBeds.Values)
        {
            if (lOBed.Name == psFile && lOBed.Gain >= pfGain && lOBed.Source != null && lOBed.Source.isPlaying)
                return true;
        }

        return false;
    }

    // The bed named has faded out and is not playing (the tests).
    public bool IsSilent(string psFile)
    {
        foreach (Bed lOBed in mOBeds.Values)
        {
            if (lOBed.Name == psFile && (lOBed.Gain > 0f || (lOBed.Source != null && lOBed.Source.isPlaying)))
                return false;
        }

        return true;
    }
}
