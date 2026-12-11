using System.Collections.Generic;
using UnityEngine;
using UnderworldRevisited.Build;
using UWDataImport;
using UWDataImport.Presentation;
using UWDataImport.UWData;
using Object = UnityEngine.Object;

namespace UWCoop
{
    // THE PAPERDOLL'S BODY (per user 2026-12-08: "can we add a body button that lets you pick from all the paperdoll
    // options? I noticed the Dwarf has no paperdoll ... add the dwarf face-forward sprite as the default paperdoll for the
    // dwarf and an option in the body menu"). A look's Body (CoopLook.Body):
    //   Usual   the save's own body (the five of its sex the creation offers); the mountain folk: Figure
    //   1..10   a picture of BODIES.GR + 1, either sex (the men's five first, as the game counts them); the armour's
    //           pictures follow the body's sex (ARMOR_M / ARMOR_F)
    //   Figure  the look's figure standing and facing the viewer (the mountain folk's usual one the mountainman), at the
    //           creature picture's own size, its feet at the body's feet, in the look's colours. The armour's pictures
    //           are drawn for a human body and would hang in the air round it: none is drawn over a figure (what is worn
    //           is still worn, and clicked off the paperdoll where it would be drawn).
    //   12..21  the other game's BODIES.GR picture - 12 (per user 2026-12-08: "recursively making UW2 portait/menu/body
    //           content available in UW1"), freed from its page by its own game's rule and drawn where this game's
    //           body of the same number would stand, pixel for pixel (both games' bodies are 36x69 in the same pose):
    //           this game's armour over it, of its sex.
    // The four paperdolls draw it (first game UWPaperdollView and UWModernSessionUw1, second game UWGameScreenUw2 and
    // UWModernSessionUw2, the modern panel's figure in UWModernPanel), and the creation's left page (CoopCreationPortrait).
    // Nothing is changed before Apply: a game without co-op draws its own body.
    public static class CoopBodies
    {
        public const byte Usual = 0;
        public const int Pictures = 10;
        public const byte Figure = Pictures + 1;
        public const byte OtherFirst = Figure + 1;
        public const byte PsxFirst = OtherFirst + Pictures;
        public const byte Last = PsxFirst + Pictures - 1;

        // The mountain folk's choices in the body grid, their own figures and nothing else (per user 2026-12-10: "make it so
        // the dwarf's only 'body' options are the only two dwarf sprites we have"). The grid's numbers only, never a look's
        // Body: choosing one chooses the look's figure.
        public const byte DwarfFirst = Last + 1;

        public static List<ushort> DwarfFigures(DataImport pOData, bool pbSecondGame)
        {
            return CoopLook.Choices(pOData, pbSecondGame, CoopLook.RaceMountainFolk).ConvertAll(c => c.ObjectId);
        }

        // The figure a grid number past the bodies stands for; 0 (the usual one) for any other.
        public static ushort DwarfFigure(DataImport pOData, bool pbSecondGame, byte pyChoice)
        {
            List<ushort> luFigures = pyChoice >= DwarfFirst ? DwarfFigures(pOData, pbSecondGame) : null;

            return luFigures != null && pyChoice - DwarfFirst < luFigures.Count ? luFigures[pyChoice - DwarfFirst] : (ushort)0;
        }

        // The grid's set for bodies (CoopPortraitGrid), apart from the portraits' sets.
        public const byte GridSet = 16;

        private const int BodyTypes = 5; // UWPaperdollRules.BodyTypes: five bodies a sex, the men's first
        private const int FeetRoom = 2;  // rows under the figure's feet, as the bodies stand
        private const int FacingView = 4;

        public static string Name(byte pyBody)
        {
            if (pyBody >= DwarfFirst)
                return "dwarf " + (pyBody - DwarfFirst + 1);

            int liPicture = PictureOf(pyBody);
            int liOther = OtherPictureOf(pyBody);

            if (liOther >= 0)
                return (IsPsx(pyBody) ? "PlayStation" : CoopOtherGame.Name) + " " + fPictureName(liOther);

            return pyBody == Figure ? "figure" : liPicture < 0 ? "usual" : fPictureName(liPicture);
        }

        private static string fPictureName(int piPicture)
        {
            return piPicture < BodyTypes ? "man " + (piPicture + 1) : "woman " + (piPicture - BodyTypes + 1);
        }

        // The picture a body choice of the other game's, or of the Japanese PlayStation disc's (CoopPs1: its ten bodies stand
        // where the other game's do, 36x69 in the same pose), is - 0 to 9, the men's five first - -1 for neither.
        public static int OtherPictureOf(byte pyBody)
        {
            return pyBody >= OtherFirst && pyBody <= Last ? (pyBody - OtherFirst) % Pictures : -1;
        }

        public static bool IsPsx(byte pyBody)
        {
            return pyBody >= PsxFirst && pyBody <= Last;
        }

        // The BODIES.GR picture a body choice is, -1 for none (Usual, Figure).
        public static int PictureOf(byte pyBody)
        {
            return pyBody >= 1 && pyBody <= Pictures ? pyBody - 1 : -1;
        }

        public static bool IsFemalePicture(int piPicture)
        {
            return piPicture >= BodyTypes;
        }

        public static bool WantsFigure(CoopLook pOLook)
        {
            return pOLook != null && (pOLook.Body == Figure || CoopMountainFolk.IsMountainFolk(pOLook) || CoopRaces.FixedFigureBody(pOLook.Race));
        }

        // The grid's bodies: the ten pictures, the figure, then the other game's ten (where its files are) and the PlayStation
        // disc's ten (where the disc is).
        // The mountain folk get their figures alone (where there are none to be had, the bodies).
        public static List<CoopPortraits.Face> All(DataImport pOData, bool pbSecondGame, CoopLook pOLook)
        {
            List<CoopPortraits.Face> lOList = new List<CoopPortraits.Face>();

            if (CoopMountainFolk.IsMountainFolk(pOLook))
            {
                int liCount = DwarfFigures(pOData, pbSecondGame).Count;

                for (int liAt = 0; liAt < liCount; liAt++)
                    lOList.Add(new CoopPortraits.Face { Set = GridSet, Index = (byte)(DwarfFirst + liAt) });

                if (lOList.Count > 0)
                    return lOList;
            }

            for (int liBody = 1; liBody <= Last; liBody++)
            {
                if ((liBody >= OtherFirst && liBody < PsxFirst && !CoopOtherGame.Available) || (liBody >= PsxFirst && !CoopPsx.Available))
                    continue;

                lOList.Add(new CoopPortraits.Face { Set = GridSet, Index = (byte)liBody });
            }

            return lOList;
        }

        // ------------------------------------------------------------------ what the paperdolls draw now

        // Counted up whenever it changes: the paperdolls build their pictures again.
        public static int Version { get; private set; }

        // The BODIES.GR picture chosen, -1 for the save's own.
        public static int ChosenPicture { get; private set; } = -1;

        // A picture of the co-op layer's stands where the body would (the figure, or the other game's body).
        public static bool ShowsFigure => msOFigure != null;

        // No armour drawn over it: the figure (the other game's body takes this game's armour).
        public static bool HidesArmour => msOFigure != null && !mbOtherBody;

        private static bool mbOtherBody;

        public static int PictureFor(int piSaveBody)
        {
            return ChosenPicture >= 0 ? ChosenPicture : piSaveBody;
        }

        private static Color32[] msOFigure;
        private static int miFigureWidth, miFigureHeight;
        private static Vector2Int msOFigureHotspot;
        private static Texture2D msOShared;
        private static Sprite msOSharedSprite;
        private static int miSharedVersion = -1;

        // The look's body for the paperdolls (CoopSession, when the look changes, in the dungeon: the creatures'
        // pictures are loaded there).
        public static void Apply(DataImport pOData, bool pbSecondGame, CoopLook pOLook, bool pbFemale)
        {
            // (The mountain folk's paperdoll is their figure, whatever body a record names.)
            byte lyBody = pOLook == null || CoopMountainFolk.IsMountainFolk(pOLook) ? Usual : pOLook.Body;

            ChosenPicture = PictureOf(lyBody);
            msOFigure = null;
            mbOtherBody = false;

            int liOther = OtherPictureOf(lyBody);

            // The other game's body: drawn over this game's of the same number, whose sex the armour takes.
            if (liOther >= 0 && fOtherBodyPixels(liOther, IsPsx(pOLook.Body), out msOFigure, out miFigureWidth, out miFigureHeight, out msOFigureHotspot))
            {
                ChosenPicture = liOther;
                mbOtherBody = true;
            }
            else if (WantsFigure(pOLook) && fFigurePixels(pOData, pbSecondGame, pOLook, pbFemale, out msOFigure, out miFigureWidth, out miFigureHeight,
                out msOFigureHotspot))
            {
                ChosenPicture = -1;
            }

            Version++;
            Debug.Log("[Coop] the paperdoll's body: " + (mbOtherBody ? Name(pOLook.Body) + " (" + miFigureWidth + "x" + miFigureHeight + ")"
                : msOFigure != null ? "the figure standing (" + miFigureWidth + "x" + miFigureHeight + ")"
                : ChosenPicture >= 0 ? Name((byte)(ChosenPicture + 1)) : "the save's own")
                + (pOLook != null && pOLook.Body == Figure && msOFigure == null ? " (the figure has no standing picture)" : string.Empty)
                + (liOther >= 0 && !mbOtherBody ? " (the other game's body could not be read)" : string.Empty));
        }

        // The modern panel's figure of body and armour (UWModernHudArt.BuildFreeFigure, pOFigure at piFigureX/Y on the
        // page): the other game's body where this game's bare body piBody shows through the armour.
        public static UWPicture SwapFreeBody(UWTextures pOTextures, int piBody, UWPicture pOFigure, int piFigureX, int piFigureY)
        {
            if (!mbOtherBody || msOFigure == null || pOTextures == null || pOFigure == null)
                return pOFigure;

            UWPicture lOBare = UWHudArt.ComposePaperdoll(pOTextures, piBody, new List<UWPicture>(), new List<(int X, int Y)>(), out int liBareX, out int liBareY);

            if (lOBare == null)
                return pOFigure;

            int liDx = liBareX - piFigureX;
            int liDy = liBareY - piFigureY;

            for (int liY = 0; liY < miFigureHeight; liY++)
            {
                for (int liX = 0; liX < miFigureWidth; liX++)
                {
                    int liAtX = liDx + liX;
                    int liAtY = liDy + liY;

                    if (liAtX < 0 || liAtY < 0 || liAtX >= pOFigure.Width || liAtY >= pOFigure.Height)
                        continue;

                    UWColor32 lONow = pOFigure.Get(liAtX, liAtY);
                    UWColor32 lOWas = liX < lOBare.Width && liY < lOBare.Height ? lOBare.Get(liX, liY) : default(UWColor32);

                    // Armour over the body there: kept.
                    if (lONow.R != lOWas.R || lONow.G != lOWas.G || lONow.B != lOWas.B || lONow.A != lOWas.A)
                        continue;

                    Color32 lOColour = msOFigure[((miFigureHeight - 1 - liY) * miFigureWidth) + liX];

                    pOFigure.Set(liAtX, liAtY, new UWColor32 { R = lOColour.r, G = lOColour.g, B = lOColour.b, A = lOColour.a });
                }
            }

            return pOFigure;
        }

        // A new picture of the figure (the caller's to destroy) piWidth x piHeight, its feet at the body's feet; null
        // where none is shown.
        public static Texture2D NewFigureTexture(int piWidth, int piHeight, FilterMode peFilter, string psName = "Coop body figure")
        {
            return msOFigure != null ? fPlace(msOFigure, miFigureWidth, miFigureHeight, msOFigureHotspot, piWidth, piHeight, peFilter, psName) : null;
        }

        // The first game's classic paperdoll (UWPaperdollView): its bodies are opaque, the page itself their background -
        // MAIN.BYT's at the body's place, pixel for pixel (UWPageFreer) - and the page draws black behind them, so the
        // figure stands on that page.
        public static Texture2D NewFigureOnPage(UWTextures pOTextures, int piWidth, int piHeight, FilterMode peFilter)
        {
            if (msOFigure == null)
                return null;

            UWPicture lOMain = pOTextures != null ? UWMainFrame.Picture(pOTextures) : null;

            if (lOMain == null || lOMain.Width < UWPaperdollBuilder.PaperdollBodyX + piWidth || lOMain.Height < UWPaperdollBuilder.PaperdollBodyY + piHeight)
                return NewFigureTexture(piWidth, piHeight, peFilter);

            Color32[] lOPage = new Color32[piWidth * piHeight];

            for (int liRow = 0; liRow < piHeight; liRow++)
            {
                for (int liColumn = 0; liColumn < piWidth; liColumn++)
                {
                    UWColor32 lOColour = lOMain.Get(UWPaperdollBuilder.PaperdollBodyX + liColumn, UWPaperdollBuilder.PaperdollBodyY + liRow);

                    // The picture's rows top down, the texture's bottom up.
                    lOPage[((piHeight - 1 - liRow) * piWidth) + liColumn] = new Color32(lOColour.R, lOColour.G, lOColour.B, 255);
                }
            }

            return fPlace(msOFigure, miFigureWidth, miFigureHeight, msOFigureHotspot, piWidth, piHeight, peFilter, "Coop body figure (page)", lOPage);
        }

        // A new picture of a look's figure (the caller's to destroy), as Apply would show it: the creation's left page.
        public static Texture2D NewFigureTexture(DataImport pOData, bool pbSecondGame, CoopLook pOLook, bool pbFemale, int piWidth, int piHeight)
        {
            if (!fFigurePixels(pOData, pbSecondGame, pOLook, pbFemale, out Color32[] lOPixels, out int liWidth, out int liHeight, out Vector2Int lOHotspot))
                return null;

            return fPlace(lOPixels, liWidth, liHeight, lOHotspot, piWidth, piHeight, FilterMode.Point, "Coop body figure (creation)");
        }

        // The figure's picture kept here (the second game's pages share their pictures): built again when the body or
        // the size changes.
        public static Texture2D SharedFigureTexture(int piWidth, int piHeight)
        {
            if (msOFigure == null)
                return null;

            if (msOShared == null || miSharedVersion != Version || msOShared.width != piWidth || msOShared.height != piHeight)
            {
                fDropShared();
                msOShared = NewFigureTexture(piWidth, piHeight, FilterMode.Point, "Coop body figure (shared)");
                miSharedVersion = Version;
            }

            return msOShared;
        }

        public static Sprite SharedFigureSprite(int piWidth, int piHeight)
        {
            Texture2D lOTexture = SharedFigureTexture(piWidth, piHeight);

            if (lOTexture == null)
                return null;

            if (msOSharedSprite == null || msOSharedSprite.texture != lOTexture)
                msOSharedSprite = Sprite.Create(lOTexture, new Rect(0, 0, lOTexture.width, lOTexture.height), new Vector2(0.5f, 0.5f), 1f);

            return msOSharedSprite;
        }

        private static void fDropShared()
        {
            if (msOSharedSprite != null)
                Object.Destroy(msOSharedSprite);

            if (msOShared != null)
                Object.Destroy(msOShared);

            msOSharedSprite = null;
            msOShared = null;
        }

        // The modern panel's figure (UWModernPanel): the figure where the bare body piBody stands freed from its page, at
        // that body's place (pOOrigin as UWModernHudArt.BuildFreeFigure gives it); null where none is shown.
        public static Texture2D NewFreeFigure(UWTextures pOTextures, int piBody, FilterMode peFilter, out Vector2Int pOOrigin)
        {
            pOOrigin = Vector2Int.zero;

            // (The other game's body wears the armour: SwapFreeBody.)
            if (!HidesArmour || pOTextures == null)
                return null;

            UWPicture lOBare = UWHudArt.ComposePaperdoll(pOTextures, piBody, new List<UWPicture>(), new List<(int X, int Y)>(), out int liX, out int liY);

            if (lOBare == null)
                return null;

            pOOrigin = new Vector2Int(liX, liY);

            return NewFigureTexture(lOBare.Width, lOBare.Height, peFilter, "Coop body figure (panel)");
        }

        // ------------------------------------------------------------------ what is worn, beside a figure

        // (Per user 2026-12-10: "for paperdolls that can't show the armor overlay, can we just show a scaled down version
        // of the sprite of the object to the left of the approximate spot where that armor would sit?") Each worn piece's
        // own picture at half size beside the figure's head, chest, hands, legs or feet, never over the figure nor over
        // what the slots on that side hold (a piece moves up or down past it); a click or a drag there is one on that
        // piece's place.
        public struct WornPiece
        {
            public UWArmorItemMap.BodySlot Slot;
            public int Id;            // the thing: its picture is OBJECTS.GR's of this number
            public UWTexture Picture;
            public Rect At;           // the picture, on the game's 320 x 200 screen, rows from the top
            public Rect Hit;          // the part of it that shows
        }

        private const int BoxWidth = 36;      // both games' bare bodies
        private const int BoxHeight = 69;
        private const float MostOutside = 10; // how far left of the body's place a piece may stand

        private static readonly UWArmorItemMap.BodySlot[] msPieceSlots =
        {
            UWArmorItemMap.BodySlot.Helmet, UWArmorItemMap.BodySlot.Chest, UWArmorItemMap.BodySlot.Gloves,
            UWArmorItemMap.BodySlot.Legs, UWArmorItemMap.BodySlot.Boots
        };

        private static readonly float[] mfPieceHeights = { 0.08f, 0.33f, 0.53f, 0.72f, 0.93f }; // down the figure

        private static readonly List<WornPiece> msOWorn = new List<WornPiece>();

        // The pieces to draw beside the body's place of pOGeometry; none where the paperdoll takes its armour.
        public static List<WornPiece> Worn(UWTextures pOTextures, System.Func<UWArmorItemMap.BodySlot, UWObject> pFEquipped,
            UWPaperdollGeometry pOGeometry)
        {
            msOWorn.Clear();

            if (!HidesArmour || pOTextures == null || pFEquipped == null || pOGeometry == null)
                return msOWorn;

            int[] liOutline = fOutline();
            int liTop = -1, liBottom = -1, liEdge = BoxWidth;

            for (int liRow = 0; liRow < BoxHeight; liRow++)
            {
                if (liOutline[liRow] >= BoxWidth)
                    continue;

                liTop = liTop < 0 ? liRow : liTop;
                liBottom = liRow;
                liEdge = Mathf.Min(liEdge, liOutline[liRow]);
            }

            if (liTop < 0)
                return msOWorn;

            fObstacles(pOTextures, pFEquipped, pOGeometry);

            float lfFree = 0f; // the first row under the piece above

            for (int liAt = 0; liAt < msPieceSlots.Length; liAt++)
            {
                UWObject lOItem = pFEquipped(msPieceSlots[liAt]);
                UWTexture lOPicture = lOItem != null ? pOTextures.GetTextureByType(UWTexture.TextureTypes.OBJECTS, lOItem.ID) : null;

                if (lOPicture == null)
                    continue;

                RectInt lOShown = fShown(lOPicture);
                float lfWidth = lOShown.width * 0.5f;
                float lfHeight = lOShown.height * 0.5f;
                float lfWanted = Mathf.Round(2f * (liTop + (mfPieceHeights[liAt] * (liBottom - liTop)) - (lfHeight * 0.5f))) * 0.5f;

                // The nearest row to the wanted one where it covers nothing; else the wanted one. Never on the piece above.
                float lfBest = Mathf.Max(lfFree, Mathf.Min(lfWanted, BoxHeight + 2 - lfHeight));
                float lfBestLeft = fLeftOf(liOutline, liEdge, lfBest, lfWidth, lfHeight);

                for (int liStep = 0; liStep <= 96; liStep++)
                {
                    // 0, +0.5, -0.5, +1, -1, ...
                    float lfRow = lfWanted + (((liStep + 1) / 2) * ((liStep & 1) == 1 ? 0.5f : -0.5f));

                    if (lfRow < lfFree || lfRow > BoxHeight + 2 - lfHeight)
                        continue;

                    float lfAtLeft = fLeftOf(liOutline, liEdge, lfRow, lfWidth, lfHeight);

                    if (fCovers(new Rect(pOGeometry.BodyX + lfAtLeft, pOGeometry.BodyY + lfRow, lfWidth, lfHeight)))
                        continue;

                    lfBest = lfRow;
                    lfBestLeft = lfAtLeft;

                    break;
                }

                lfFree = lfBest + lfHeight + 0.5f;

                Rect lOHit = new Rect(pOGeometry.BodyX + lfBestLeft, pOGeometry.BodyY + lfBest, lfWidth, lfHeight);

                msOWorn.Add(new WornPiece
                {
                    Slot = msPieceSlots[liAt],
                    Id = lOItem.ID,
                    Picture = lOPicture,
                    Hit = lOHit,
                    At = new Rect(lOHit.x - (lOShown.x * 0.5f), lOHit.y - (lOShown.y * 0.5f), lOPicture.Width * 0.5f, lOPicture.Height * 0.5f)
                });
            }

            return msOWorn;
        }

        // Just left of the figure as far as it reaches in the rows a piece takes.
        private static float fLeftOf(int[] piOutline, int piEdge, float pfRow, float pfWidth, float pfHeight)
        {
            int liNear = BoxWidth;

            for (int liRow = Mathf.Max(0, Mathf.FloorToInt(pfRow)); liRow < Mathf.Min(BoxHeight, Mathf.CeilToInt(pfRow + pfHeight)); liRow++)
                liNear = Mathf.Min(liNear, piOutline[liRow]);

            return Mathf.Max(-MostOutside, Mathf.Floor(2f * ((liNear < BoxWidth ? liNear : piEdge) - 1f - pfWidth)) * 0.5f);
        }

        // What the ring, hand and shoulder slots left of the figure show: each thing's picture centred on its slot.
        private static readonly List<Rect> msOObstacles = new List<Rect>();

        private static void fObstacles(UWTextures pOTextures, System.Func<UWArmorItemMap.BodySlot, UWObject> pFEquipped,
            UWPaperdollGeometry pOGeometry)
        {
            msOObstacles.Clear();

            foreach ((UWArmorItemMap.BodySlot leSlot, float lfX, float lfY, float lfSize) in pOGeometry.IconSlots)
            {
                if (lfX + (lfSize * 0.5f) > pOGeometry.BodyX + (BoxWidth / 2))
                    continue;

                UWObject lOItem = pFEquipped(leSlot);
                UWTexture lOPicture = lOItem != null ? pOTextures.GetTextureByType(UWTexture.TextureTypes.OBJECTS, lOItem.ID) : null;

                if (lOPicture == null)
                    continue;

                bool lbRing = leSlot == UWArmorItemMap.BodySlot.LeftRing || leSlot == UWArmorItemMap.BodySlot.RightRing;
                RectInt lOShown = fShown(lOPicture);

                msOObstacles.Add(new Rect(lfX + (lfSize * 0.5f) - (lOPicture.Width * 0.5f) + lOShown.x,
                    lfY + (lfSize * 0.5f) - (lbRing ? pOGeometry.RingIconYOffset : 0f) - (lOPicture.Height * 0.5f) + lOShown.y,
                    lOShown.width, lOShown.height));
            }
        }

        private static bool fCovers(Rect pOAt)
        {
            foreach (Rect lOObstacle in msOObstacles)
            {
                if (lOObstacle.Overlaps(pOAt))
                    return true;
            }

            return false;
        }

        private static readonly Dictionary<UWTexture, RectInt> msOShownParts = new Dictionary<UWTexture, RectInt>();

        // The part of a picture that shows (rows from the top).
        private static RectInt fShown(UWTexture pOPicture)
        {
            if (msOShownParts.TryGetValue(pOPicture, out RectInt lOShown))
                return lOShown;

            // Clear as the icons have it (UWUploadPixels.IconIndices): the second game's pictures by their own colour 0.
            byte[] lyOwn = pOPicture.ZeroIsClear ? pOPicture.PaletteIndices : null;
            UWColor32[] lyPixels = pOPicture.GetUWColor32();
            int liLeft = pOPicture.Width, liTop = pOPicture.Height, liRight = -1, liBottom = -1;

            for (int liAt = 0; liAt < lyPixels.Length; liAt++)
            {
                if (lyOwn != null ? liAt >= lyOwn.Length || lyOwn[liAt] == 0 : lyPixels[liAt].A == 0)
                    continue;

                liLeft = Mathf.Min(liLeft, liAt % pOPicture.Width);
                liRight = Mathf.Max(liRight, liAt % pOPicture.Width);
                liTop = Mathf.Min(liTop, liAt / pOPicture.Width);
                liBottom = Mathf.Max(liBottom, liAt / pOPicture.Width);
            }

            lOShown = liRight < 0 ? new RectInt(0, 0, pOPicture.Width, pOPicture.Height)
                : new RectInt(liLeft, liTop, liRight - liLeft + 1, liBottom - liTop + 1);
            msOShownParts[pOPicture] = lOShown;

            return lOShown;
        }

        // The piece drawn at a point of that screen (rows from the top), null for none: the classic pages' clicks.
        public static UWArmorItemMap.BodySlot? WornAt(float pfX, float pfRow)
        {
            if (!HidesArmour)
                return null;

            foreach (WornPiece lOPiece in msOWorn)
            {
                Rect lOHit = lOPiece.Hit;

                // Half a pixel round it: the pieces are small.
                if (new Rect(lOHit.x - 0.5f, lOHit.y - 0.5f, lOHit.width + 1f, lOHit.height + 1f).Contains(new Vector2(pfX, pfRow)))
                    return lOPiece.Slot;
            }

            return null;
        }

        private static int[] msOOutline;
        private static int miOutlineVersion = -1;

        // The figure's leftmost column in each row of a body's place (rows from the top), the place's width where the row
        // has none of it - laid there as fPlace lays it.
        private static int[] fOutline()
        {
            if (msOOutline != null && miOutlineVersion == Version)
                return msOOutline;

            msOOutline = new int[BoxHeight];
            miOutlineVersion = Version;

            int liLeft = (BoxWidth / 2) - msOFigureHotspot.x;
            int liBottom = FeetRoom - (miFigureHeight - msOFigureHotspot.y);

            for (int liRow = 0; liRow < BoxHeight; liRow++)
            {
                int liFigureRow = BoxHeight - 1 - liRow - liBottom;

                msOOutline[liRow] = BoxWidth;

                if (liFigureRow < 0 || liFigureRow >= miFigureHeight)
                    continue;

                for (int liColumn = Mathf.Max(0, -liLeft); liColumn < miFigureWidth && liLeft + liColumn < BoxWidth; liColumn++)
                {
                    if (msOFigure[(liFigureRow * miFigureWidth) + liColumn].a == 0)
                        continue;

                    msOOutline[liRow] = liLeft + liColumn;

                    break;
                }
            }

            return msOOutline;
        }

        // ------------------------------------------------------------------ the grid's pictures

        // A body's picture for the grid (the caller's to destroy): a picture freed from its page as the modern panel shows
        // it, the figure (pOLook's, as Apply would show it) in a box of a body's size.
        public static Texture2D GridPicture(DataImport pOData, bool pbSecondGame, byte pyBody, CoopLook pOLook, bool pbFemale)
        {
            if (pOData == null || pOData.Textures == null)
                return null;

            int liPicture = PictureOf(pyBody);
            int liOther = OtherPictureOf(pyBody);
            UWPicture lOBare = UWHudArt.ComposePaperdoll(pOData.Textures, liPicture >= 0 ? liPicture : 0, new List<UWPicture>(), new List<(int X, int Y)>(),
                out _, out _);

            if (lOBare == null)
                return null;

            if (liPicture >= 0)
                return UWTextureFactory.FromPicture(lOBare, FilterMode.Point, "Coop body " + liPicture);

            if (liOther >= 0 && IsPsx(pyBody))
                return NewOtherBodyTexture(pyBody, lOBare.Width, lOBare.Height);

            if (liOther >= 0)
            {
                UWPicture lOOther = fOtherBody(liOther);

                return lOOther != null ? UWTextureFactory.FromPicture(lOOther, FilterMode.Point, "Coop body (other game) " + liOther) : null;
            }

            CoopLook lOLook = pOLook != null ? pOLook.Copy() : new CoopLook();

            if (pyBody >= DwarfFirst)
                lOLook.ObjectId = DwarfFigure(pOData, pbSecondGame, pyBody);

            lOLook.Body = Figure;

            if (!fFigurePixels(pOData, pbSecondGame, lOLook, pbFemale, out Color32[] lOPixels, out int liWidth, out int liHeight, out Vector2Int lOHotspot))
                return null;

            return fPlace(lOPixels, liWidth, liHeight, lOHotspot, lOBare.Width, Mathf.Max(lOBare.Height, liHeight + FeetRoom), FilterMode.Point, "Coop body figure (grid)");
        }

        // A new picture of the other game's body piOther (the caller's to destroy) in a box piWidth x piHeight, its feet
        // at a body's feet: the creation's left page.
        public static Texture2D NewOtherBodyTexture(byte pyBody, int piWidth, int piHeight)
        {
            if (!fOtherBodyPixels(OtherPictureOf(pyBody), IsPsx(pyBody), out Color32[] lOPixels, out int liWidth, out int liHeight, out Vector2Int lOHotspot))
                return null;

            return fPlace(lOPixels, liWidth, liHeight, lOHotspot, piWidth, piHeight, FilterMode.Point, "Coop body (other game, creation)");
        }

        // ------------------------------------------------------------------ inside

        // The other game's bare body freed from its page by its own game's rule (UWPaperdollBuilder.BuildFigure), null
        // without its files.
        private static UWPicture fOtherBody(int piOther)
        {
            DataImport lOOther = CoopOtherGame.Data;

            if (lOOther == null || lOOther.Textures == null || piOther < 0 || piOther >= Pictures)
                return null;

            try
            {
                return UWHudArt.ComposePaperdoll(lOOther.Textures, piOther, new List<UWPicture>(), new List<(int X, int Y)>(), out _, out _);
            }
            catch (System.Exception lOProblem)
            {
                Debug.LogWarning("[Coop] the other game's body " + piOther + " could not be freed: " + lOProblem.Message);

                return null;
            }
        }

        // Its pixels as fFigurePixels gives a figure's (rows bottom up), the hotspot such that fPlace lays it on a box of
        // its own size exactly (the bodies of both games lie at the same place on their pages).
        private static bool fOtherBodyPixels(int piOther, bool pbPsx, out Color32[] pOPixels, out int piWidth, out int piHeight, out Vector2Int pOHotspot)
        {
            pOPixels = null;
            piWidth = piHeight = 0;
            pOHotspot = Vector2Int.zero;

            // The disc's body: its picture's rows top down, the colour 0 clear.
            if (pbPsx)
            {
                CoopPs1.Image lOPsx = CoopPsx.Body(piOther);

                if (lOPsx == null)
                    return false;

                piWidth = lOPsx.Width;
                piHeight = lOPsx.Height;
                pOPixels = new Color32[piWidth * piHeight];

                for (int liY = 0; liY < piHeight; liY++)
                {
                    for (int liX = 0; liX < piWidth; liX++)
                    {
                        int liFrom = ((liY * piWidth) + liX) * 4;

                        pOPixels[((piHeight - 1 - liY) * piWidth) + liX] = new Color32(lOPsx.Rgba[liFrom], lOPsx.Rgba[liFrom + 1], lOPsx.Rgba[liFrom + 2], lOPsx.Rgba[liFrom + 3]);
                    }
                }

                pOHotspot = new Vector2Int(piWidth / 2, piHeight - FeetRoom);

                return true;
            }

            UWPicture lOBody = fOtherBody(piOther);

            if (lOBody == null || lOBody.Width <= 0 || lOBody.Height <= 0)
                return false;

            piWidth = lOBody.Width;
            piHeight = lOBody.Height;
            pOPixels = new Color32[piWidth * piHeight];

            for (int liY = 0; liY < piHeight; liY++)
            {
                for (int liX = 0; liX < piWidth; liX++)
                {
                    UWColor32 lOColour = lOBody.Get(liX, liY);

                    pOPixels[((piHeight - 1 - liY) * piWidth) + liX] = new Color32(lOColour.R, lOColour.G, lOColour.B, lOColour.A);
                }
            }

            pOHotspot = new Vector2Int(piWidth / 2, piHeight - FeetRoom);

            return true;
        }

        // The look's figure's first idle picture facing the viewer (the walk's where it has no idle), rows bottom up as
        // Unity keeps them; the hotspot from the picture's top left (x the anchor's column, y the rows above the feet).
        private static bool fFigurePixels(DataImport pOData, bool pbSecondGame, CoopLook pOLook, bool pbFemale, out Color32[] pOPixels,
            out int piWidth, out int piHeight, out Vector2Int pOHotspot)
        {
            pOPixels = null;
            piWidth = piHeight = 0;
            pOHotspot = Vector2Int.zero;

            UWCritterAtlas lOAtlas = CoopLookScreen.BuildFigureAtlas(pOData, pbSecondGame, pOLook, pbFemale, true, out bool lbForeign, out _);

            if (lOAtlas == null || lOAtlas.Texture == null)
                return false;

            try
            {
                bool lbSecondSlots = pbSecondGame != lbForeign;
                int[] liSlots = lbSecondSlots
                    ? new[] { UWCritterAtlasBuilder.Uw2Slot(0, FacingView), UWCritterAtlasBuilder.Uw2Slot(1, FacingView) }
                    : new[] { UWCritterAnimations.SlotIdleFirstDirection + FacingView, UWCritterAnimations.SlotWalkFirstDirection + FacingView };

                foreach (int liSlot in liSlots)
                {
                    int[] liFrames = lOAtlas.GetFramesForSlot(liSlot);

                    if (liFrames == null || liFrames.Length == 0 || liFrames[0] < 0 || liFrames[0] >= lOAtlas.Sizes.Length)
                        continue;

                    int liFrame = liFrames[0];
                    Vector2Int lOSize = lOAtlas.Sizes[liFrame];

                    if (lOSize.x <= 0 || lOSize.y <= 0)
                        continue;

                    Rect lOUv = lOAtlas.UvRects[liFrame];
                    int liX = Mathf.RoundToInt(lOUv.x * lOAtlas.Texture.width);
                    int liY = Mathf.RoundToInt(lOUv.y * lOAtlas.Texture.height);
                    Color[] lOColours = lOAtlas.Texture.GetPixels(liX, liY, lOSize.x, lOSize.y);

                    pOPixels = new Color32[lOColours.Length];

                    for (int liAt = 0; liAt < lOColours.Length; liAt++)
                        pOPixels[liAt] = lOColours[liAt];

                    piWidth = lOSize.x;
                    piHeight = lOSize.y;
                    pOHotspot = lOAtlas.Hotspots[liFrame];

                    return true;
                }

                return false;
            }
            catch (UnityException lOError)
            {
                Debug.LogWarning("[Coop] the paperdoll's figure could not be read: " + lOError.Message);

                return false;
            }
            finally
            {
                CoopLookScreen.DropFigureAtlas(lOAtlas);
            }
        }

        // The figure in a box piBoxWidth x piBoxHeight, clear or on pOBackground (bottom up): its anchor in the middle, its
        // feet FeetRoom rows above the bottom (what does not fit is cut off); its clear pixels leave the background.
        private static Texture2D fPlace(Color32[] pOPixels, int piWidth, int piHeight, Vector2Int pOHotspot, int piBoxWidth, int piBoxHeight,
            FilterMode peFilter, string psName, Color32[] pOBackground = null)
        {
            if (piBoxWidth <= 0 || piBoxHeight <= 0)
                return null;

            Color32[] lOBox = pOBackground != null && pOBackground.Length == piBoxWidth * piBoxHeight ? pOBackground : new Color32[piBoxWidth * piBoxHeight];
            int liLeft = (piBoxWidth / 2) - pOHotspot.x;
            int liBottom = FeetRoom - (piHeight - pOHotspot.y); // the picture's bottom row, counted up from the box's

            for (int liRow = 0; liRow < piHeight; liRow++)
            {
                int liY = liBottom + liRow;

                if (liY < 0 || liY >= piBoxHeight)
                    continue;

                for (int liColumn = 0; liColumn < piWidth; liColumn++)
                {
                    int liX = liLeft + liColumn;

                    Color32 lOColour = pOPixels[(liRow * piWidth) + liColumn];

                    if (liX >= 0 && liX < piBoxWidth && lOColour.a != 0)
                        lOBox[(liY * piBoxWidth) + liX] = lOColour;
                }
            }

            Texture2D lOTexture = new Texture2D(piBoxWidth, piBoxHeight, TextureFormat.RGBA32, false)
            {
                name = psName,
                filterMode = peFilter,
                wrapMode = TextureWrapMode.Clamp
            };

            lOTexture.SetPixels32(lOBox);
            lOTexture.Apply(false, false);

            return lOTexture;
        }
    }
}
