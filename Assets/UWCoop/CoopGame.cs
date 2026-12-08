using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // The two games asked one way. The first game's player is UWCharacter and its Interaction; the second game's is its
    // session's vitals and game screen (the first game's components stand idle in that scene, with numbers nothing runs).
    // Everything of the co-op that asks about this machine's player asks here.
    public static class CoopGame
    {
        // A world of the second game runs.
        public static bool IsUw2 => UWGameRun.IsSecondGameWorld;

        // The game the next start builds, "uw1" or "uw2"; null while the level loader has not chosen yet.
        public static string Chosen
        {
            get
            {
                if (UnderworldRevisited.UWSettings.Game == null)
                    return null;

                return UnderworldRevisited.UWSettings.Game.Game == UWGame.Uw2 ? "uw2" : "uw1";
            }
        }

        // The world is built behind logos and menus, so a loaded level alone is not "playing".
        public static bool IsPlaying(out UWLevelLoader pOLoader)
        {
            pOLoader = UWScene.LevelLoader;

            UWIntroPlayer lOIntro = UWScene.IntroPlayer;

            if (pOLoader == null || pOLoader.CurrentLevel == null || UWMainMenu.IsOpen || (lOIntro != null && lOIntro.IsPlaying))
                return false;

            if (Chosen == "uw2")
                return IsUw2 && UWWorldViewUw2.Current != null && UWGameScreenUw2.Current != null && Vitals != null
                    && !UWCharacterCreationScreenUw2.IsAnyOpen;

            // IsStartingNewGame stays set after the restart; do not ask it.
            return UWScene.Character != null && UWScene.Player != null && !UWCharacterCreationScreen.IsAnyOpen;
        }

        // The tile of the first level a new game starts on (known to be open; the test scenarios go there and back).
        public static int StartTileX => IsUw2 ? UWGameProfileUw2.NewGameTileX : 32;

        public static int StartTileY => IsUw2 ? UWGameProfileUw2.NewGameTileY : 2;

        // This machine's player's numbers, null before they run.
        public static UWPlayerVitals Vitals => UWPlayerAvatar.CurrentVitals;

        // A line in the game's own message scroll. False while there is none to write to.
        public static bool Say(string psText)
        {
            if (IsUw2)
            {
                if (UWGameScreenUw2.Current == null)
                    return false;

                UWGameScreenUw2.Say(psText);

                return true;
            }

            if (UWScene.Character == null)
                return false;

            UWScene.Character.AddMessage(psText);

            return true;
        }

        // The feet in the original's height units.
        public static int FeetZPos
        {
            get
            {
                if (IsUw2)
                    return UWVitalsUw2.Current != null ? UWVitalsUw2.Current.FeetZPos : 0;

                return UWScene.Character != null ? UWScene.Character.GetFeetZPos() : 0;
            }
        }

        public static int BodyHeightZ
        {
            get
            {
                if (IsUw2)
                    return UWVitalsUw2.Current != null ? UWVitalsUw2.Current.BodyHeightZ : 0;

                return UWScene.Character != null ? UWScene.Character.GetBodyHeightZ() : 0;
            }
        }

        public static bool IsFemale
        {
            get
            {
                if (IsUw2)
                {
                    UWPlayerFile lOFile = UWGameSession.Current != null ? UWGameSession.Current.PlayerFileUw2 : null;

                    return lOFile != null && UWPlayerRecordUw2.IsFemale(lOFile);
                }

                return UWScene.Character != null && !UWScene.Character.IsMale;
            }
        }

        // The character's name, empty before there is one.
        public static string CharacterName
        {
            get
            {
                if (IsUw2)
                {
                    UWPlayerFile lOFile = UWGameSession.Current != null ? UWGameSession.Current.PlayerFileUw2 : null;

                    return lOFile != null ? UWPlayerRecordUw2.Name(lOFile) ?? string.Empty : string.Empty;
                }

                UWLevelLoader lOLoader = UWScene.LevelLoader;

                return lOLoader != null && lOLoader.UWDataImporter != null && lOLoader.UWDataImporter.InitialPlayer != null
                    ? lOLoader.UWDataImporter.InitialPlayer.Name ?? string.Empty : string.Empty;
            }
        }

        // The character's face in HEADS.GR, as the conversation shows it: body + 5 for a woman.
        public static int Portrait
        {
            get
            {
                if (IsUw2)
                {
                    UWPlayerFile lOFile = UWGameSession.Current != null ? UWGameSession.Current.PlayerFileUw2 : null;

                    return lOFile != null ? UWPlayerRecordUw2.BodyPortrait(lOFile) : 0;
                }

                return UWConversationLayout.PlayerPortrait(fFirstPlayer());
            }
        }

        // The class, 0 to 7 (string block 2 from UWStringIds.ClassNameBase); -1 before there is one.
        public static int CharacterClass
        {
            get
            {
                if (IsUw2)
                {
                    UWPlayerFile lOFile = UWGameSession.Current != null ? UWGameSession.Current.PlayerFileUw2 : null;

                    return lOFile != null ? UWPlayerRecordUw2.CharacterClass(lOFile) : -1;
                }

                UWPlayerData lOPlayer = fFirstPlayer();

                return lOPlayer != null ? lOPlayer.CharacterClass : -1;
            }
        }

        private static UWPlayerData fFirstPlayer()
        {
            UWLevelLoader lOLoader = UWScene.LevelLoader;

            return lOLoader != null && lOLoader.UWDataImporter != null ? lOLoader.UWDataImporter.InitialPlayer : null;
        }

        // The player's inventory and its weapon hand's slot, as the game's attack takes it (8 minus the handedness bit); null
        // before there is one.
        public static UWInventoryModel WeaponHand(out UWArmorItemMap.BodySlot peSlot)
        {
            peSlot = UWArmorItemMap.BodySlot.RightHandSlot;

            if (IsUw2)
            {
                UWGameScreenUw2 lOScreen = UWGameScreenUw2.Current;

                if (lOScreen == null)
                    return null;

                peSlot = UWInventoryModel.FromSavegameSlot(lOScreen.WeaponHandSlot);

                return lOScreen.Inventory;
            }

            UWInventoryModel lOModel = UWScene.Inventory != null ? UWScene.Inventory.Model : null;

            if (lOModel != null)
                peSlot = UWArmourProtection.GetWeaponSlot(lOModel.IsLeftHanded);

            return lOModel;
        }

        // What the weapon hand holds (the fist, object 15, when it is empty).
        public static int WeaponInHand
        {
            get
            {
                UWInventoryModel lOInventory = WeaponHand(out UWArmorItemMap.BodySlot leSlot);
                UWObject lOItem = lOInventory != null ? lOInventory.GetEquipped(leSlot) : null;

                return lOItem != null ? lOItem.ID : UWCombat.FistObjectId;
            }
        }

        public static bool WeaponDrawn
        {
            get
            {
                if (IsUw2)
                    return UWGameScreenUw2.Command == UWGameScreenUw2.CommandEnum.Fight;

                return UWScene.Interaction != null && UWScene.Interaction.IsCombatModeActive;
            }
        }

        public static void PutWeaponAway()
        {
            if (IsUw2)
                UWGameScreenUw2.LeaveFight();
            else if (UWScene.Interaction != null)
                UWScene.Interaction.IsCombatModeActive = false;
        }

        // The player makes camp as the sleep key does (in the bedroll when one is carried), or lies down in a bed (the second
        // game's). Goes by the game's own way in, so the co-op hook sees it (UWCoopHooks.SleepWanted).
        public static void Camp(bool pbBed)
        {
            if (IsUw2)
            {
                UWSleepUw2 lOSleep = UWSleepUw2.Current;

                if (lOSleep == null)
                    return;

                if (pbBed)
                    lOSleep.InBed();
                else
                    lOSleep.Camp(UWGameScreenUw2.Current != null ? UWGameScreenUw2.Current.Inventory : null);

                return;
            }

            if (UWScene.ItemDrag != null)
                UWScene.ItemDrag.CampByKey();
        }

        // A line of the game's own (string block 1, in the port's numbering).
        public static string GeneralLine(UWLevelLoader pOLoader, int piIndex)
        {
            return pOLoader != null && pOLoader.UWDataImporter != null ? UWText.General(pOLoader.UWDataImporter, piIndex) : string.Empty;
        }

        // The death the game would have had comes now (the downed state ended without a revival).
        public static void DieNow(UWLevelLoader pOLoader)
        {
            if (IsUw2)
            {
                UWDeathUw2 lOSecond = UWWorldViewUw2.Current != null ? UWWorldViewUw2.Current.GetComponent<UWDeathUw2>() : null;

                if (lOSecond != null)
                    lOSecond.CoopDieNow();

                return;
            }

            UWDeath lOFirst = pOLoader != null ? pOLoader.GetComponent<UWDeath>() : null;

            if (lOFirst != null)
                lOFirst.CoopDieNow();
        }

        // The map is open over the view.
        public static bool IsMapOpen
        {
            get
            {
                if (IsUw2)
                    return UWMapScreenUw2.IsOpen;

                return UWScene.GameUi != null && UWScene.GameUi.Map != null && UWScene.GameUi.Map.IsMapVisible;
            }
        }

        // The level the open map shows (0-based, as UWLevelLoader.CurrentLevelIndex), -1 while no map is open. The page can
        // be turned to other levels, so it is not always the player's own: a private field of each game's map screen (the
        // first game's notes model, UWHudMap.mONotes, keeps it 0-based; the second's UWMapScreenUw2.miLevel 1-based).
        public static int MapLevelShown
        {
            get
            {
                if (!IsMapOpen)
                    return -1;

                if (IsUw2)
                {
                    UWMapScreenUw2 lOScreen = Object.FindAnyObjectByType<UWMapScreenUw2>();
                    object lOLevel = lOScreen != null ? fPrivate(lOScreen, "miLevel") : null;

                    return lOLevel is int liLevel ? liLevel - 1 : -1;
                }

                object lONotes = UWScene.GameUi != null && UWScene.GameUi.Map != null ? fPrivate(UWScene.GameUi.Map, "mONotes") : null;

                return lONotes is UWMapNotesModel lOModel ? lOModel.ShownLevel : -1;
            }
        }

        private static object fPrivate(object pOOwner, string psField)
        {
            System.Reflection.FieldInfo lOField = pOOwner.GetType().GetField(psField, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

            return lOField != null ? lOField.GetValue(pOOwner) : null;
        }

        // This machine's game saved into one of its slots (1-4), as the game's own save menu does it; null, or what failed.
        public static string SaveSlot(int piSlot, string psDescription)
        {
            if (piSlot < 1 || piSlot > 4)
                return "there is no slot " + piSlot;

            return IsUw2 ? UWWorldViewUw2.Save(piSlot, psDescription) : UWSavegameWriter.Save(piSlot, psDescription);
        }

        // A conversation is open on this machine.
        public static bool IsTalking => IsUw2 ? UWConversationScreenUw2.IsOpen : UWConversationController.IsAnyOpen;

        // The open map draws its notes again (a private step of each game's map screen).
        public static void RefreshMapNotes()
        {
            object lOMap = null;
            string lsStep;

            if (IsUw2)
            {
                lOMap = Object.FindAnyObjectByType<UWMapScreenUw2>();
                lsStep = "fShowNotes";
            }
            else
            {
                lOMap = UWScene.GameUi != null ? UWScene.GameUi.Map : null;
                lsStep = "fRefreshMapNotes";
            }

            System.Reflection.MethodInfo lORefresh = lOMap != null
                ? lOMap.GetType().GetMethod(lsStep, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                : null;

            if (lORefresh != null)
                lORefresh.Invoke(lOMap, null);
        }
    }
}
