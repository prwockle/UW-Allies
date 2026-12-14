using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport;
using UWDataImport.UWData;

namespace UWCoop
{
    // PAPERDOLL INSPECTION on the other player (per user 2026-12-11, as DFU Allies' other-player paperdoll window): the inspection
    // key (the comma, -coop-inspectkey), or /inspect in the chat line, asks the other player's game for their gear. It answers
    // with what only it knows - a picture of their figure with the armour on it, put together from its own paperdoll's pieces (the
    // body they chose, the armour's pictures), and a line for each thing they wear - and this window shows it in a card over the
    // view in the game's font: Escape, Enter or a click closes it. The picture and the lines go in pieces (a frame holds 4 KB). Nothing
    // is asked of the other player first, and they are not told: what is shown is what anyone sees of a figure in the dungeon, plus
    // the names of the things worn (not their enchantments or condition). The world runs on behind the card as it does behind the
    // game's own windows (this player cannot move while it is open, as for the questions).
    public sealed class CoopInspect
    {
        private const float WaitSeconds = 6f;

        // What a card shows.
        public sealed class Card
        {
            public string Title = string.Empty;
            public string Class = string.Empty;
            public Texture2D Figure;
            public readonly List<string> Lines = new List<string>();
        }

        private float mfAskedAt = -1f;
        private byte[][] mPieces;
        private int miGot;

        public Card Shown { get; private set; }

        public bool IsOpen => Shown != null;

        public bool Waiting => mfAskedAt >= 0f;

        // For the log and the tests: answers shown, requests answered.
        public int Opened { get; private set; }

        public int Answered { get; private set; }

        public void Reset()
        {
            Close();
            mfAskedAt = -1f;
            mPieces = null;
            miGot = 0;
        }

        // The inspection key, /inspect, or a test: asks the other player for their gear; false (and the reason in the scroll) when it cannot be asked now.
        public bool Ask(CoopSession pOSession)
        {
            string lsPeer = pOSession.PeerName.Length > 0 ? pOSession.PeerName : "Nobody";

            if (!pOSession.InGame || pOSession.Loader == null || !pOSession.HelloOk || !pOSession.PartnerInWorld || !pOSession.Join.InWorld)
            {
                CoopGame.Say("* " + lsPeer + " is not in the dungeon with you.");

                return false;
            }

            if (Waiting || IsOpen)
                return false;

            mfAskedAt = Time.unscaledTime;
            pOSession.Net.Send(CoopProtocol.EncodeInspect(CoopProtocol.InspectKind.Ask, 0, 0, null, 0, 0));
            Debug.Log("[Coop] inspect: asked " + lsPeer + " for their gear");

            return true;
        }

        public void Tick(CoopSession pOSession)
        {
            if (Waiting && Time.unscaledTime - mfAskedAt > WaitSeconds)
            {
                mfAskedAt = -1f;
                mPieces = null;
                CoopGame.Say("* " + (pOSession.PeerName.Length > 0 ? pOSession.PeerName : "The other player") + " did not answer.");
                Debug.Log("[Coop] inspect: no answer");
            }

            if (!IsOpen)
                return;

            Keyboard lOKeyboard = Keyboard.current;

            if (!pOSession.InGame || !pOSession.PartnerInWorld || UWBack.Takes(UWBackOwner.CharacterCreation) || UWScreenUi.WasLeftClicked()
                || (lOKeyboard != null && (lOKeyboard.enterKey.wasPressedThisFrame || lOKeyboard.numpadEnterKey.wasPressedThisFrame || lOKeyboard.spaceKey.wasPressedThisFrame)))
                Close();
        }

        public void Close()
        {
            if (Shown == null)
                return;

            if (Shown.Figure != null)
                Object.Destroy(Shown.Figure);

            Shown = null;
        }

        public void OnMessage(CoopSession pOSession, CoopProtocol.InspectKind peKind, int piIndex, int piCount, byte[] pyData)
        {
            if (peKind == CoopProtocol.InspectKind.Ask)
            {
                fAnswer(pOSession);

                return;
            }

            if (!Waiting)
                return;

            if (mPieces == null || mPieces.Length != piCount)
            {
                mPieces = new byte[piCount][];
                miGot = 0;
            }

            if (mPieces[piIndex] == null)
                miGot++;

            mPieces[piIndex] = pyData;

            if (miGot < piCount)
                return;

            byte[] lyBlob;

            using (MemoryStream lOJoined = new MemoryStream())
            {
                foreach (byte[] lyPiece in mPieces)
                    lOJoined.Write(lyPiece, 0, lyPiece.Length);

                lyBlob = lOJoined.ToArray();
            }

            mPieces = null;
            mfAskedAt = -1f;
            fShow(pOSession, lyBlob);
        }

        // ------------------------------------------------------------------ the owner's side

        private void fAnswer(CoopSession pOSession)
        {
            if (!pOSession.InGame || pOSession.Loader == null)
                return;

            byte[] lyBlob;

            try
            {
                lyBlob = fBuildBlob(pOSession);
            }
            catch (System.Exception lOProblem)
            {
                Debug.LogWarning("[Coop] inspect: the answer could not be made: " + lOProblem.Message);

                return;
            }

            int liCount = Mathf.Max(1, (lyBlob.Length + CoopProtocol.InspectPieceBytes - 1) / CoopProtocol.InspectPieceBytes);

            if (liCount > 250)
                return;

            for (int liAt = 0; liAt < liCount; liAt++)
            {
                int liOffset = liAt * CoopProtocol.InspectPieceBytes;
                int liLength = Mathf.Min(CoopProtocol.InspectPieceBytes, lyBlob.Length - liOffset);

                pOSession.Net.Send(CoopProtocol.EncodeInspect(CoopProtocol.InspectKind.Piece, (byte)liAt, (byte)liCount, lyBlob, liOffset, liLength));
            }

            Answered++;
            Debug.Log("[Coop] inspect: " + pOSession.PeerName + " looked at this player's gear, sent " + lyBlob.Length + " bytes in " + liCount + " pieces");
        }

        // The answer: the figure's picture (a PNG, length first) and the lines.
        private static byte[] fBuildBlob(CoopSession pOSession)
        {
            byte[] lyPicture = fFigurePng() ?? new byte[0];
            List<string> lsLines = fLines(pOSession);

            using (MemoryStream lOStream = new MemoryStream())
            using (BinaryWriter lOWriter = new BinaryWriter(lOStream, Encoding.UTF8))
            {
                lOWriter.Write(lyPicture.Length);
                lOWriter.Write(lyPicture);
                lOWriter.Write((byte)Mathf.Min(lsLines.Count, 255));

                for (int liAt = 0; liAt < lsLines.Count && liAt < 255; liAt++)
                    lOWriter.Write(lsLines[liAt]);

                lOWriter.Flush();

                return lOStream.ToArray();
            }
        }

        private static readonly (UWArmorItemMap.BodySlot Slot, string Label)[] msSlots =
        {
            (UWArmorItemMap.BodySlot.Helmet, "head"),
            (UWArmorItemMap.BodySlot.Chest, "chest"),
            (UWArmorItemMap.BodySlot.Gloves, "hands"),
            (UWArmorItemMap.BodySlot.Legs, "legs"),
            (UWArmorItemMap.BodySlot.Boots, "feet"),
            (UWArmorItemMap.BodySlot.LeftRing, "ring"),
            (UWArmorItemMap.BodySlot.RightRing, "ring"),
            (UWArmorItemMap.BodySlot.LeftOffHandSlot, "held"),
            (UWArmorItemMap.BodySlot.RightOffHandSlot, "held")
        };

        // A line for what is wielded (weapon and shield hands) and each thing worn; the empty places say nothing.
        private static List<string> fLines(CoopSession pOSession)
        {
            List<string> lsLines = new List<string>();
            UWInventoryModel lOInventory = CoopGame.WeaponHand(out UWArmorItemMap.BodySlot leWeaponSlot);
            DataImport lOData = pOSession.Loader != null ? pOSession.Loader.UWDataImporter : null;

            if (lOInventory == null || lOData == null)
                return lsLines;

            UWObject lOWeapon = lOInventory.GetEquipped(leWeaponSlot);

            lsLines.Add("weapon: " + (lOWeapon == null ? "bare hands" : fName(lOData, lOWeapon)));

            UWObject lOShield = lOInventory.GetEquipped(UWArmourProtection.GetShieldSlot(lOInventory.IsLeftHanded));

            if (lOShield != null)
                lsLines.Add((UWPlayerCritterRow.IsShield(lOShield.ID) ? "shield: " : "off hand: ") + fName(lOData, lOShield));

            foreach ((UWArmorItemMap.BodySlot lSlot, string lsLabel) in msSlots)
            {
                UWObject lOItem = lOInventory.GetEquipped(lSlot);

                if (lOItem != null)
                    lsLines.Add(lsLabel + ": " + fName(lOData, lOItem));
            }

            return lsLines;
        }

        private static string fName(DataImport pOData, UWObject pOItem)
        {
            int liCount = UWStackRules.CountAtLeastOne(pOItem);

            return liCount > 1 ? liCount + " " + UWText.ObjectName(pOData, pOItem.ID, true, false, "0x" + pOItem.ID.ToString("X2"))
                : UWText.ObjectName(pOData, pOItem.ID, false, true, "0x" + pOItem.ID.ToString("X2"));
        }

        // The figure as the character panel builds it for a back of its own: the body and the armour in the classic order, freed from
        // the page (UWModernHudArt.BuildFreeFigure), the body chosen in co-op where it has its own. Null without a running game.
        private static byte[] fFigurePng()
        {
            IUWModernSession lOSession = UWModernUi.Session;
            DataImport lOData = lOSession != null ? lOSession.Data : null;
            IUWModernArt lOArt = lOSession != null ? lOSession.Art : null;

            if (lOData == null || lOData.Textures == null || lOArt == null)
                return null;

            UWTextures lOTextures = lOData.Textures;
            UWPaperdollGeometry lOGeometry = UWPaperdollGeometry.Of(lOTextures);
            Texture2D lOFigure = CoopBodies.NewFreeFigure(lOTextures, lOArt.FigureBody, FilterMode.Point, out Vector2Int _);
            bool lbOwn = lOFigure == null;

            if (lbOwn)
            {
                UWTexture[] lOPieces =
                {
                    lOArt.FigureSource(UWModernFigurePiece.Helmet), lOArt.FigureSource(UWModernFigurePiece.Gloves), lOArt.FigureSource(UWModernFigurePiece.Legs),
                    lOArt.FigureSource(UWModernFigurePiece.Chest), lOArt.FigureSource(UWModernFigurePiece.Boots)
                };

                lOFigure = UWModernHudArt.BuildFreeFigure(lOTextures, lOArt.FigureBody, lOPieces, new[]
                {
                    new Vector2Int(lOGeometry.ArmourX[UWPaperdollGeometry.Helmet], lOGeometry.ArmourY[UWPaperdollGeometry.Helmet]),
                    new Vector2Int(lOGeometry.ArmourX[UWPaperdollGeometry.Gloves], lOGeometry.ArmourY[UWPaperdollGeometry.Gloves]),
                    new Vector2Int(lOGeometry.ArmourX[UWPaperdollGeometry.Legs], lOGeometry.ArmourY[UWPaperdollGeometry.Legs] + lOArt.FigureLegsDrop),
                    new Vector2Int(lOGeometry.ArmourX[UWPaperdollGeometry.Chest], lOGeometry.ArmourY[UWPaperdollGeometry.Chest]),
                    new Vector2Int(lOGeometry.ArmourX[UWPaperdollGeometry.Boots], lOGeometry.ArmourY[UWPaperdollGeometry.Boots])
                }, FilterMode.Point, out Vector2Int _);
            }

            if (lOFigure == null)
                return null;

            byte[] lyPng = fPng(lOFigure);

            Object.Destroy(lOFigure);

            return lyPng;
        }

        // A texture as a PNG, readable or not (copied through a render texture then).
        private static byte[] fPng(Texture2D pOTexture)
        {
            if (pOTexture.isReadable)
                return pOTexture.EncodeToPNG();

            RenderTexture lORender = RenderTexture.GetTemporary(pOTexture.width, pOTexture.height, 0, RenderTextureFormat.ARGB32);
            RenderTexture lOWas = RenderTexture.active;
            Texture2D lOCopy = new Texture2D(pOTexture.width, pOTexture.height, TextureFormat.RGBA32, false);

            try
            {
                Graphics.Blit(pOTexture, lORender);
                RenderTexture.active = lORender;
                lOCopy.ReadPixels(new Rect(0f, 0f, pOTexture.width, pOTexture.height), 0, 0);
                lOCopy.Apply();

                return lOCopy.EncodeToPNG();
            }
            finally
            {
                RenderTexture.active = lOWas;
                RenderTexture.ReleaseTemporary(lORender);
                Object.Destroy(lOCopy);
            }
        }

        // ------------------------------------------------------------------ the viewer's side

        private void fShow(CoopSession pOSession, byte[] pyBlob)
        {
            try
            {
                Card lOCard = new Card { Title = pOSession.PeerName };

                using (MemoryStream lOStream = new MemoryStream(pyBlob, false))
                using (BinaryReader lOReader = new BinaryReader(lOStream, Encoding.UTF8))
                {
                    int liPicture = lOReader.ReadInt32();

                    if (liPicture < 0 || liPicture > 64 * 1024)
                        throw new InvalidDataException("picture size");

                    byte[] lyPng = lOReader.ReadBytes(liPicture);

                    if (lyPng.Length > 0)
                    {
                        Texture2D lOFigure = new Texture2D(2, 2, TextureFormat.RGBA32, false);

                        if (lOFigure.LoadImage(lyPng))
                        {
                            lOFigure.filterMode = FilterMode.Point;
                            lOFigure.wrapMode = TextureWrapMode.Clamp;
                            lOCard.Figure = lOFigure;
                        }
                        else
                        {
                            Object.Destroy(lOFigure);
                        }
                    }

                    int liLines = lOReader.ReadByte();

                    for (int liAt = 0; liAt < liLines; liAt++)
                        lOCard.Lines.Add(lOReader.ReadString());
                }

                DataImport lOData = pOSession.Loader != null ? pOSession.Loader.UWDataImporter : null;
                CoopProtocol.Pose lOPose = pOSession.Remote;

                if (lOData != null)
                {
                    string lsClass = CoopRaces.IsTrilkhai(pOSession.RemoteLook) ? CoopRaces.Name(CoopRaces.Trilkhai)
                        : lOPose.CharacterClass <= 7 ? UWCharacterText.TitleCase(UWCharacterText.ClassName(lOData.Strings, lOPose.CharacterClass)) : string.Empty;

                    lOCard.Class = string.IsNullOrEmpty(lsClass) ? "level " + lOPose.CharacterLevel : UWText.F("hud.sheet.class_level", lsClass, lOPose.CharacterLevel);
                }

                Close();
                Shown = lOCard;
                Opened++;
                Debug.Log("[Coop] inspect: " + pOSession.PeerName + "'s gear is shown: figure " + (lOCard.Figure != null ? lOCard.Figure.width + "x" + lOCard.Figure.height : "none")
                    + ", " + lOCard.Lines.Count + " lines: " + string.Join("; ", lOCard.Lines));
            }
            catch (System.Exception lOProblem) when (lOProblem is EndOfStreamException || lOProblem is IOException || lOProblem is InvalidDataException)
            {
                Debug.LogWarning("[Coop] inspect: the answer was not understood: " + lOProblem.Message);
            }
        }
    }
}
