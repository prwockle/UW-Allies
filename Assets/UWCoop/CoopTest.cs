using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // Drives the game for runs nobody watches (switches in CoopOptions). Added only when a test switch is
    // given. Reaches into private parts of the port by reflection: the intro's finish step and the
    // character creation screen's steps.
    public sealed partial class CoopTest : MonoBehaviour
    {
        private static readonly int[][] Hops =
        {
            new[] { -2, 0 }, new[] { 0, 2 }, new[] { 0, -2 }, new[] { 3, 0 }, new[] { -3, 0 }, new[] { 0, 3 },
            new[] { 0, -3 }, new[] { 1, 1 }, new[] { -1, -1 }, new[] { 4, 0 }, new[] { -4, 0 }, new[] { 0, 4 }, new[] { 0, -4 }
        };

        private CoopSession mOSession;
        private CoopOptions mOOptions;

        private bool mbAutoStarted;
        private float mfNextAutoTry;
        private float mfNextSkip;
        private int miTaps;
        private float mfFirstTap;
        private bool mbMenuShot;
        private bool mbMenuIntro;
        private int miAutoTries;

        private bool mbSaid;

        private int miHop = -1;
        private float mfHopCheckAt;
        private Vector3 mOHopFrom;
        private bool mbApproached;

        private int miTargetIndex = -1;
        private bool mbNoCreature;
        private bool mbSeenTarget;
        private float mfGoneAt = -1f;
        private bool mbKilled;
        private float mfKilledAt;
        private float mfPartnerInSince = -1f;
        private float mfFirstFaceAt;
        private int miHits;
        private float mfNextHit;
        private float mfNextClose;
        private int miLastHp = int.MinValue;
        private int miLastXp = int.MinValue;
        private int miLastTargetHp = int.MinValue;
        private int miWatchIndex = -1;
        private string msLastTargetState = string.Empty;
        private bool mbNoItem;
        private bool mbItemChosen;
        private int miItemTx;
        private int miItemTy;
        private int miItemKind;
        private Vector3 mOItemAt;
        private string msItemTileHolds = string.Empty;
        private float mfItemSeenAt = -1f;
        private bool mbPickedUp;
        private float mfPickedAt;
        private bool mbPutDown;
        private float mfPutAt;
        private UWDoor mODoor;
        private Vector3 mODoorAt;
        private int miDoorTileX;
        private int miDoorTileY;
        private bool mbDoorChosen;
        private bool mbNoDoor;
        private bool mbDoorOpened;
        private float mfDoorOpenedAt;
        private float mfDoorSeenOpenAt = -1f;

        private bool mbFaced;
        private float mfFacedAt;
        private Vector3 mOFacedTarget;
        private Vector3 mOLastRemoteFlat;
        private float mfRemoteStillSince;

        private bool mbShotDone;
        private int miBurstTaken = 1;
        private float mfNextBurst;
        private int miPaceStep;
        private int miPaceRefused;
        private float mfNextPace;

        private void Update()
        {
            mOSession = CoopSession.Instance;

            if (mOSession == null)
                return;

            mOOptions = mOSession.Options;

            CoopShot.Flush();
            fAutoStart();
            fSheet();

            if (mOSession.InGame && mOSession.Loader != null)
            {
                fWatchHealth();
                fSay();
                fApproachAndFace(mOSession.Loader);
                fJoinScenario(mOSession.Loader);
                fNoteScenario(mOSession.Loader);
                fThrowScenario(mOSession.Loader);
                fInspectScenario(mOSession.Loader);
                fShieldScenario(mOSession.Loader);
                fArrowScenario(mOSession.Loader);
                fDropsScenario(mOSession.Loader);
                fAmbientScenario(mOSession.Loader);
                fLeverScenario(mOSession.Loader);
                fQuestScenario();
                fTalkScenario(mOSession.Loader);
                fTravelScenario(mOSession.Loader);
                fPartyScenario(mOSession.Loader);
                fRestScenario(mOSession.Loader);
                fSpawnScenario(mOSession.Loader);
                fMapScenario(mOSession.Loader);
                fCallScenario();
                fGotoScenario();
                fSolidScenario();
                fFollowReport();
                fBringScenario();
                fCoopSaveScenario();
                fWipeScenario();
                fRulesScenario();
                fMenuScenario();
                fWarmScenario(mOSession.Loader);
                fEffectsScenario();
                fMusicScenario();
                fPs1MusicScenario();
                fSwingScenario();
                fVoiceScenario();
                fPortraitScenario(mOSession.Loader);
                fDwarfScenario();
                fRaceScenario();
                fStandScenario(mOSession.Loader);
                fHealScenario();
                fSlotScenario(mOSession.Loader);
                fDownSelf();
                fPace();
                fLookScenario(mOSession.Loader);
                fShot(mOSession.Loader);
                fBurst();
            }

            if (mOOptions.QuitAfter > 0f && Time.realtimeSinceStartup > mOOptions.QuitAfter)
            {
                Debug.Log("[Coop] -coop-quit reached, quitting");
                Application.Quit();
            }
        }

        // -coop-lookmenu: 8 s in (and greeted) the appearance screen opens and is driven as a player would, a step every
        // 1.5 s, with shots of its pages (PATH_look1.png ... next to -coop-shot): blue reds two steps brighter, red greys,
        // the second person of the list, tall, Done.
        private int miLookStep = -1;
        private float mfNextLookStep;

        private void fLookScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.LookMenu || miLookStep >= 99 || Time.unscaledTime < mfNextLookStep)
                return;

            if (miLookStep < 0)
            {
                // In the host's world first: the join rebuilds the scene and closes the screen (a slow join, 2026-12-08).
                if (Time.unscaledTime - mOSession.InGameSince < 8f || !mOSession.HelloOk || !mOSession.CanOpenLookScreen
                    || (!mOSession.IsHost && !mOSession.Join.InWorld))
                    return;

                mOSession.OpenLookScreen(pOLoader);
                miLookStep = 0;
                mfNextLookStep = Time.unscaledTime + 1.5f;
                Debug.Log("[Coop] scenario: appearance screen " + (mOSession.LookScreen.IsOpen ? "open" : "DID NOT OPEN"));

                return;
            }

            mfNextLookStep = Time.unscaledTime + 1.5f;

            CoopLookScreen lOScreen = mOSession.LookScreen;

            if (!lOScreen.IsOpen)
            {
                Debug.Log("[Coop] scenario: appearance screen closed before step " + miLookStep);
                miLookStep = 99;

                return;
            }

            switch (miLookStep++)
            {
                case 0: fLookShot(1); break;
                case 1: fLookPress("Colors"); fLookShot(2); break;
                case 2:
                    fLookPress(lOScreen.Answers()[0]);
                    fLookSlide("Hue", 220);
                    fLookSlide("Saturation", 6);
                    break;
                case 3: fLookShot(5); break;
                case 4:
                    fLookPress("Done");
                    fLookPress(lOScreen.Answers().Count > 3 ? lOScreen.Answers()[1] : lOScreen.Answers()[0]);
                    fLookSlide("Hue", 0);
                    fLookSlide("Brightness", 4);
                    fLookPress("Done");
                    fLookPress("Done");
                    break;
                case 5:
                    fLookPress("Figure");
                    fLookShot(3);
                    Debug.Log("[Coop] scenario: appearance screen, figures: " + string.Join(", ", lOScreen.Answers()));
                    break;
                case 6:
                    // Past the usual figure and the first person (often the usual one itself).
                    List<string> lsFigures = lOScreen.Answers();

                    fLookPress(lsFigures.Count > 3 ? lsFigures[2] : lsFigures.Count > 1 ? lsFigures[1] : "Done");

                    // The list stays until Done (per user 2026-12-08): still there, the figure chosen lit.
                    Debug.Log("[Coop] scenario: appearance screen, the figure list " + (lOScreen.Answers().Contains("Done") && lOScreen.Answers().Contains("Usual")
                        ? "stays after a choice" : "DID NOT STAY"));
                    fLookPress("Done");
                    break;
                case 7: fLookPress("Size"); fLookPress("Tall"); break;
                case 8: fLookShot(4); break;
                default:
                    fLookPress("Done");
                    miLookStep = 99;
                    break;
            }
        }

        private void fLookPress(string psAnswer)
        {
            bool lbPressed = mOSession.LookScreen.Press(psAnswer);

            Debug.Log("[Coop] scenario: appearance screen, " + psAnswer + (lbPressed ? "" : " NOT THERE (" + string.Join(", ", mOSession.LookScreen.Answers()) + ")"));
        }

        private void fLookSlide(string psSlider, int piValue)
        {
            bool lbSet = mOSession.LookScreen.Slide(psSlider, piValue);

            Debug.Log("[Coop] scenario: appearance screen, " + psSlider + " " + piValue + (lbSet ? "" : " NOT SET"));
        }

        private void fLookShot(int piNumber)
        {
            if (string.IsNullOrEmpty(mOOptions.ShotPath))
                return;

            string lsPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(mOOptions.ShotPath) ?? string.Empty,
                System.IO.Path.GetFileNameWithoutExtension(mOOptions.ShotPath) + "_look" + piNumber + System.IO.Path.GetExtension(mOOptions.ShotPath));

            CoopShot.Take(lsPath);
            Debug.Log("[Coop] screenshot requested: " + lsPath);
        }

        // -coop-level N: the host goes to level N a few seconds in (the client follows by itself); true once both have been
        // there for a moment.
        private bool mbLevelGone;
        private float mfOnLevelSince = -1f;

        private bool fOnTestLevel(UWLevelLoader pOLoader)
        {
            if (mOOptions.Level <= 0)
                return true;

            int liIndex = mOOptions.Level - 1;

            if (mOSession.IsHost && !mbLevelGone && Time.unscaledTime - mOSession.InGameSince > 5f && mOSession.HasRemote
                && mOSession.Remote.Level == pOLoader.CurrentLevelIndex)
            {
                mbLevelGone = true;

                if (pOLoader.CurrentLevelIndex != liIndex)
                {
                    if (fOpenTile(pOLoader, liIndex, out int liX, out int liY))
                    {
                        Debug.Log("[Coop] scenario: the host goes to level " + mOOptions.Level + ", tile (" + liX + "," + liY + ")");
                        pOLoader.TravelTo(liIndex, liX, liY);
                    }
                    else
                    {
                        Debug.Log("[Coop] scenario: no open tile found on level " + mOOptions.Level);
                    }
                }
            }

            if (pOLoader.CurrentLevelIndex != liIndex || !mOSession.HasRemote || mOSession.Remote.Level != liIndex)
            {
                mfOnLevelSince = -1f;

                return false;
            }

            if (mfOnLevelSince < 0f)
                mfOnLevelSince = Time.unscaledTime;

            return Time.unscaledTime - mfOnLevelSince > 3f;
        }

        // -coop-swing: real blows of the second game's own attack: a full slash waiting and its hit frame (UWAttackUw2.fStrike),
        // so the whole way from the weapon to the host's creature is walked, hit roll included. Steps closer first.
        private int miSwings;
        private int miSwingSteps;
        private float mfNextSwing;

        private void fSwing(UWCritter pOTarget)
        {
            if (!mOOptions.Swing || !CoopGame.IsUw2 || miHits < 1 || miSwings >= 12 || Time.unscaledTime < mfNextSwing || UWWorldViewUw2.Current == null
                || UWVitalsUw2.Current == null || UWScene.Player == null || (CoopGame.Vitals != null && CoopGame.Vitals.CurrentHP <= 0))
                return;

            mfNextSwing = Time.unscaledTime + 1.2f;

            Vector3 lOBody = pOTarget.transform.position;
            float lfTiles = Vector2.Distance(new Vector2(mOSession.LocalFeet.x, mOSession.LocalFeet.z), new Vector2(lOBody.x, lOBody.z)) / UWWorldScale.TileSize;
            UWPlayerMovement lOMovement = UWScene.Player.GetComponent<UWPlayerMovement>();

            fFace(lOBody + Vector3.up * 12f, "creature " + miTargetIndex + " for a swing");

            if (lfTiles > 0.8f && miSwingSteps < 3 && lOMovement != null && lOMovement.TryEasyMovement(UWEasyMovement.CommandStepForward))
            {
                miSwingSteps++;
                mfNextSwing = Time.unscaledTime + 0.5f;

                return;
            }

            miSwingSteps = 0;

            UWAttackUw2 lOAttack = UWWorldViewUw2.Current.GetComponent<UWAttackUw2>();
            FieldInfo lOStateField = typeof(UWAttackUw2).GetField("mOState", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo lOStrike = typeof(UWAttackUw2).GetMethod("fStrike", BindingFlags.Instance | BindingFlags.NonPublic);
            UWPlayerAttackState lOState = lOAttack != null && lOStateField != null ? lOStateField.GetValue(lOAttack) as UWPlayerAttackState : null;

            if (lOState == null || lOStrike == null)
            {
                miSwings = int.MaxValue;
                Debug.LogWarning("[Coop] scenario: the second game's attack code is not as expected, no swings");

                return;
            }

            if (UnderworldRevisited.UWSettings.Instance != null)
                UnderworldRevisited.UWSettings.Instance.LogAttacks = true;

            lOState.SetKind(AttackTypes.Slash);
            lOState.Begin(UWCombat.FullCharge);
            lOState.StepCharge(0, 100);
            lOState.StepCharge(UWSessionClock.FineTicksPerSecond * 150 / 1000, 100);
            lOState.Release(true);
            lOState.TakePendingBlow();
            miSwings++;
            Debug.Log("[Coop] scenario: swing " + miSwings + " at creature " + miTargetIndex + " from " + lfTiles.ToString("F1") + " tiles (charge " + lOState.PendingCharge.ToString("F1") + ")");
            lOStrike.Invoke(lOAttack, null);
            lOState.Reset();
        }

        // Logs this window's player hit points and the target creature's whenever they change.
        private bool mbSheetDone;

        // Once the creature pictures are loaded: the contact sheet of them.
        private void fSheet()
        {
            if (string.IsNullOrEmpty(mOOptions.SheetPath) || mbSheetDone || (mOOptions.Game != null && CoopGame.Chosen != mOOptions.Game))
                return;

            UWLevelLoader lOLoader = UWScene.LevelLoader;
            UWDataImport.DataImport lOData = lOLoader != null ? lOLoader.UWDataImporter : null;

            if (!CoopSheet.IsReady(lOData))
                return;

            mbSheetDone = true;

            try
            {
                CoopSheet.Write(lOData, mOOptions.SheetPath);
            }
            catch (Exception lOError)
            {
                Debug.LogWarning("[Coop] contact sheet failed: " + lOError.GetType().Name + ": " + lOError.Message);
            }
        }

        // Fight: this side does not move (the host by default; the client in the control run).
        private bool StaysPut => mOOptions.Fight && (mOSession.IsHost != mOOptions.FightHost);

        private void fWatchHealth()
        {
            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (lOVitals != null && lOVitals.CurrentHP != miLastHp)
            {
                if (miLastHp != int.MinValue)
                    Debug.Log("[Coop] my hit points: " + miLastHp + " -> " + lOVitals.CurrentHP);

                miLastHp = lOVitals.CurrentHP;
            }

            if (lOVitals != null && lOVitals.Experience != miLastXp)
            {
                if (miLastXp != int.MinValue)
                    Debug.Log("[Coop] my experience: " + miLastXp + " -> " + lOVitals.Experience + " (level " + lOVitals.Level + ")");

                miLastXp = lOVitals.Experience;
            }

            fPickWatch();

            if (miTargetIndex >= 0 || miWatchIndex >= 0)
            {
                int liTarget = miTargetIndex >= 0 ? miTargetIndex : miWatchIndex;
                UWCritter lOTarget = UWCritter.AtIndex(liTarget);

                if (lOTarget != null && lOTarget.Record != null && lOTarget.Record.HitPoints != miLastTargetHp)
                {
                    if (miLastTargetHp != int.MinValue)
                        Debug.Log("[Coop] creature " + liTarget + " hit points: " + miLastTargetHp + " -> " + lOTarget.Record.HitPoints);

                    miLastTargetHp = lOTarget.Record.HitPoints;
                }

                // What it is doing: goal, its target, animation.
                if (lOTarget != null && lOTarget.Record != null)
                {
                    string lsNow = "goal " + lOTarget.Record.Goal + " (target " + lOTarget.Record.GTarg + "), attitude " + lOTarget.Record.Attitude + ", animation " + lOTarget.Record.Animation;

                    if (lsNow != msLastTargetState)
                    {
                        msLastTargetState = lsNow;
                        Debug.Log("[Coop] creature " + liTarget + " now: " + lsNow + " at " + lOTarget.transform.position);
                    }
                }
            }
        }

        // Fight, host side: it stays put, so it only watches the hostile creature the client has come next to.
        private void fPickWatch()
        {
            if (!mOOptions.Fight || !StaysPut || miWatchIndex >= 0 || !mOSession.HasRemote || (mOOptions.Level > 0 && mfOnLevelSince < 0f))
                return;

            Vector2 lORemote = new Vector2(mOSession.Remote.X, mOSession.Remote.Z);
            UWCritter lONearest = null;
            float lfBest = 6f * UWWorldScale.TileSize;

            foreach (UWCritter lOCritter in UWCritter.Active)
            {
                if (lOCritter.Index <= 1 || lOCritter.Record == null || lOCritter.Record.HitPoints <= 0 || lOCritter.Record.Attitude != UWNpc.AttitudeHostile)
                    continue;

                Vector3 lOAt = lOCritter.transform.position;
                float lfDistance = Vector2.Distance(new Vector2(lOAt.x, lOAt.z), lORemote);

                if (lfDistance < lfBest)
                {
                    lfBest = lfDistance;
                    lONearest = lOCritter;
                }
            }

            if (lONearest != null)
            {
                miWatchIndex = lONearest.Index;
                Debug.Log("[Coop] scenario: watching hostile creature " + miWatchIndex + " next to the client (" + (lfBest / UWWorldScale.TileSize).ToString("F1") + " tiles)");
            }
        }

        // ------------------------------------------------------------------ start

        // Skips the intro, then starts a new game with the first answer to every question.
        private void fAutoStart()
        {
            if (!mOOptions.AutoStart || mbAutoStarted || mOSession.InGame || (mOOptions.Game != null && CoopGame.Chosen != mOOptions.Game))
                return;

            UWIntroPlayer lOIntro = UWScene.IntroPlayer;

            if (lOIntro != null && lOIntro.IsPlaying)
            {
                if (Time.unscaledTime >= mfNextSkip)
                {
                    // First as a player does it, a key tapped, quickly again and again; the game's own skipping if that
                    // does not get through.
                    if (miTaps < 12)
                    {
                        if (miTaps++ == 0)
                            mfFirstTap = Time.unscaledTime;

                        mfNextSkip = Time.unscaledTime + 0.25f;
                        fTapSpace(lOIntro);

                        return;
                    }

                    mfNextSkip = Time.unscaledTime + 1f;

                    MethodInfo lOFinish = typeof(UWIntroPlayer).GetMethod("fFinish", BindingFlags.Instance | BindingFlags.NonPublic);

                    if (lOFinish != null)
                    {
                        Debug.Log("[Coop] autostart: skipping the intro");
                        lOFinish.Invoke(lOIntro, null);
                    }
                }

                return;
            }

            if (!UWMainMenu.IsOpen || Time.unscaledTime < mfNextAutoTry)
                return;

            mfNextAutoTry = Time.unscaledTime + 1.5f;

            // The main menu once, before anything is chosen on it.
            if (!mbMenuShot)
            {
                if (miTaps > 0)
                    Debug.Log("[Coop] autostart: main menu " + (Time.unscaledTime - mfFirstTap).ToString("F1") + " s after the first tap, "
                        + miTaps + " taps");

                mbMenuShot = true;
                fNamedShot("mainmenu");

                return;
            }

            // Then its Introduction, to be tapped away like the opening (above); then the menu again.
            if (!mbMenuIntro)
            {
                mbMenuIntro = true;
                miTaps = 0;
                UWMainMenu lOShown = FindFirstObjectByType<UWMainMenu>();

                if (lOShown != null)
                {
                    Debug.Log("[Coop] autostart: the menu's Introduction");
                    typeof(UWMainMenu).GetMethod("fPlayCutscene", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(lOShown, new object[] { 0 });
                }

                mbMenuShot = false;

                return;
            }

            try
            {
                BindingFlags leFlags = BindingFlags.Instance | BindingFlags.NonPublic;
                bool lbSecond = CoopGame.Chosen == "uw2";
                MonoBehaviour lOScreen;
                System.Type lOType = lbSecond ? typeof(UWCharacterCreationScreenUw2) : typeof(UWCharacterCreationScreen);

                if (lbSecond)
                {
                    // The second game's creation screen is made by its main menu when first asked for.
                    UWMainMenu lOMenu = FindFirstObjectByType<UWMainMenu>();

                    if (lOMenu == null || !UWMainMenu.IsUw2Menu)
                        return;

                    typeof(UWMainMenu).GetMethod("fOpenCharacterCreationUw2", leFlags)?.Invoke(lOMenu, null);
                    lOScreen = FindFirstObjectByType<UWCharacterCreationScreenUw2>();
                }
                else
                {
                    lOScreen = FindFirstObjectByType<UWCharacterCreationScreen>(FindObjectsInactive.Include);
                }

                if (lOScreen == null)
                    return;

                UWCharacterGeneration lOGeneration = lOType.GetField("mOGeneration", leFlags)?.GetValue(lOScreen) as UWCharacterGeneration;
                MethodInfo lOChoose = lOType.GetMethod("fChoose", leFlags);

                if (lOGeneration == null || !lOGeneration.IsLoaded || lOChoose == null)
                    return;

                if (++miAutoTries == 1)
                    Debug.Log("[Coop] autostart: creating a character");

                if (!lbSecond)
                    ((UWCharacterCreationScreen)lOScreen).Show();

                for (int liGuard = 0; liGuard < 80 && lOGeneration.CurrentStage != UWCharacterGeneration.Stage.Done; liGuard++)
                {
                    UWCharacterGeneration.Stage leStage = lOGeneration.CurrentStage;

                    if (leStage == UWCharacterGeneration.Stage.Name)
                    {
                        // Typed on the page and taken with its Done, as a player does; where there is none, set behind the
                        // screen's back and the page built again.
                        lOType.GetField("msTyped", leFlags)?.SetValue(lOScreen, mOOptions.Name);

                        if (CoopCreationPortrait.PressDone() && lOGeneration.CurrentStage != UWCharacterGeneration.Stage.Name)
                        {
                            Debug.Log("[Coop] autostart: Done on Name went to " + lOGeneration.CurrentStage);

                            continue;
                        }

                        lOGeneration.SetName(mOOptions.Name);

                        if (lOGeneration.CurrentStage == UWCharacterGeneration.Stage.Name)
                            break;

                        lOType.GetMethod("fRefresh", leFlags)?.Invoke(lOScreen, null);

                        continue;
                    }

                    // -coop-portraits: once, back a page from the portrait page through the screen's own Back (fPageBack, as the
                    // button and Escape do); the page before comes again and is answered anew below.
                    if (mOOptions.Portraits && leStage == UWCharacterGeneration.Stage.Portrait && msWentBack == null)
                    {
                        object lOBack = lOType.GetMethod("fPageBack", leFlags)?.Invoke(lOScreen, null);

                        msWentBack = lOBack is bool lbBack && lbBack && lOGeneration.CurrentStage < leStage ? "to " + lOGeneration.CurrentStage : "FAILED";
                        Debug.Log("[Coop] scenario: portraits: back a page from the portrait page: " + msWentBack);

                        continue;
                    }

                    if (mOOptions.Portraits && leStage == UWCharacterGeneration.Stage.Portrait)
                        fCreationPortrait();

                    if (leStage == UWCharacterGeneration.Stage.Sex || leStage == UWCharacterGeneration.Stage.Race)
                        Debug.Log("[Coop] autostart: " + leStage + " question \"" + lOGeneration.QuestionText + "\": " + string.Join(", ", lOGeneration.Choices));

                    // (The Trilkhai are asked neither a class nor a skill: fRaceCheck.)
                    if (lOGeneration.Race == CoopRaces.Trilkhai && (leStage == UWCharacterGeneration.Stage.Class || leStage == UWCharacterGeneration.Stage.Skill))
                        mbClassAsked = true;

                    if (mOOptions.Race != 0 && leStage == UWCharacterGeneration.Stage.Race)
                        fNamedShot("race", true);

                    if (mOOptions.Race != 0 && leStage == UWCharacterGeneration.Stage.Portrait)
                    {
                        fRaceCheck(lOGeneration);
                        fCreationLooks(lOGeneration.Race);
                        fNamedShot("creation", true);
                    }

                    // The first answer to every question, except -coop-female: the second one to "Choose character sex", and
                    // -coop-dwarf, -coop-goblin, -coop-trilkhai: the race's place in the race question; a race's warning
                    // answered No once (it must ask for the race again), then Yes.
                    int liAnswer = leStage == UWCharacterGeneration.Stage.Sex ? (mOOptions.Female ? 1 : 0)
                        : leStage == UWCharacterGeneration.Stage.Race ? mOOptions.Race : 0;

                    if (leStage == UWCharacterGeneration.Stage.RaceWarning && !mbWarningRefused)
                    {
                        mbWarningRefused = true;
                        liAnswer = 1;
                        Debug.Log("[Coop] scenario: races: the warning \"" + lOGeneration.QuestionText + "\" " + string.Join("/", lOGeneration.Choices)
                            + " (shown " + CoopCreationPortrait.WarningShown + ", " + CoopCreationPortrait.WarningLines + " lines)");
                        fNamedShot("warning", true);
                    }

                    if (leStage == UWCharacterGeneration.Stage.Sex)
                        Debug.Log("[Coop] autostart: Back on the first page " + CoopCreationPortrait.BackShown);

                    // Where the page has Done, as a player does it: the answer lit, then Done.
                    if (CoopCreationPortrait.DoneShown)
                    {
                        MethodInfo lOLight = lOType.GetMethod("fLight", leFlags);

                        if (leStage == UWCharacterGeneration.Stage.RaceWarning)
                            CoopCreationPortrait.PickWarning(liAnswer);
                        else if (leStage != UWCharacterGeneration.Stage.Portrait && lOLight != null)
                            lOLight.Invoke(lOScreen, lOLight.GetParameters().Length == 2 ? new object[] { liAnswer, false } : new object[] { liAnswer });

                        CoopCreationPortrait.PressDone();
                        Debug.Log("[Coop] autostart: Done on " + leStage + " with answer " + liAnswer + " went to " + lOGeneration.CurrentStage);
                    }
                    else
                    {
                        lOChoose.Invoke(lOScreen, new object[] { liAnswer });
                    }

                    if (leStage == UWCharacterGeneration.Stage.RaceWarning && liAnswer == 1)
                        Debug.Log("[Coop] scenario: races: No went back to " + lOGeneration.CurrentStage + " with race " + lOGeneration.Race
                            + (lOGeneration.CurrentStage == UWCharacterGeneration.Stage.Race && lOGeneration.Race == 0 ? " ok" : " FAILED"));

                    if (leStage == UWCharacterGeneration.Stage.Confirm)
                    {
                        // The loading line over the restart (the game's font).
                        if (mOOptions.Race != 0)
                            fNamedShot("loading", true);

                        mbAutoStarted = true;
                        Debug.Log("[Coop] autostart: character confirmed, the game restarts the scene");

                        return;
                    }
                }
            }
            catch (Exception lOError)
            {
                Debug.LogWarning("[Coop] autostart failed: " + lOError.GetType().Name + ": " + lOError.Message);
            }
        }

        private void fSay()
        {
            if (string.IsNullOrEmpty(mOOptions.Say) || mbSaid || !mOSession.HelloOk || !mOSession.HasRemote
                || Time.unscaledTime - mOSession.InGameSince < 2f)
                return;

            mbSaid = true;
            mOSession.Say(mOOptions.Say);
        }

        // ------------------------------------------------------------------ stand somewhere, look at something

        private void fApproachAndFace(UWLevelLoader pOLoader)
        {
            // The client moves about only once it is in the host's world (joining puts it beside the host).
            if (!mOSession.HelloOk || Time.unscaledTime - mOSession.InGameSince < 3f || (!mOSession.IsHost && !mOSession.Join.InWorld))
                return;

            if (!fOnTestLevel(pOLoader))
                return;

            if (mOOptions.Levels)
            {
                fLevelScenario(pOLoader);

                return;
            }

            if (mOOptions.Items)
            {
                fItemScenario(pOLoader);

                return;
            }

            if (mOOptions.Door)
            {
                fDoorScenario(pOLoader);

                return;
            }

            if (mOOptions.Creature)
            {
                fCreatureScenario(pOLoader);

                return;
            }

            // Remote player: the one that was given -coop-tele hops next to them.
            if (!mOSession.HasRemote || mOSession.Remote.Level != pOLoader.CurrentLevelIndex)
                return;

            Vector3 lORemoteFeet = new Vector3(mOSession.Remote.X, mOSession.Remote.Y, mOSession.Remote.Z);

            if (mOOptions.HasTele && !mbApproached)
            {
                mbApproached = fApproach(pOLoader, lORemoteFeet, null, mOOptions.TeleDx, mOOptions.TeleDy);

                return;
            }

            if (!mOOptions.Face)
                return;

            // Look once they stand still for 2 s; again if they move off.
            Vector3 lORemoteFlat = new Vector3(lORemoteFeet.x, 0f, lORemoteFeet.z);

            if (Vector3.Distance(lORemoteFlat, mOLastRemoteFlat) > 1f)
            {
                mOLastRemoteFlat = lORemoteFlat;
                mfRemoteStillSince = Time.unscaledTime;
            }

            if (Time.unscaledTime - mfRemoteStillSince > 2f && (!mbFaced || Vector3.Distance(lORemoteFlat, mOFacedTarget) > 8f))
                fFace(lORemoteFeet, "the other player");
        }

        // Levels: ten seconds in, the host changes to level 2 (what a flight of stairs does to the loader); the client has to
        // follow by itself. At 35 s the client changes back to level 1's start; the host has to follow.
        private bool mbLevelOut;
        private bool mbLevelBack;

        private void fLevelScenario(UWLevelLoader pOLoader)
        {
            float lfSince = Time.unscaledTime - mOSession.InGameSince;

            if (mOSession.IsHost && !mbLevelOut && lfSince > 10f && mOSession.HasRemote && mOSession.Remote.Level == pOLoader.CurrentLevelIndex)
            {
                mbLevelOut = true;

                if (!fOpenTile(pOLoader, 1, out int liX, out int liY))
                {
                    Debug.Log("[Coop] scenario: no open tile found on level 2");

                    return;
                }

                Debug.Log("[Coop] scenario: the host changes to level 2, tile (" + liX + "," + liY + ")");
                pOLoader.TravelTo(1, liX, liY);
            }
            else if (!mOSession.IsHost && !mbLevelBack && lfSince > 35f && pOLoader.CurrentLevelIndex == 1)
            {
                mbLevelBack = true;
                Debug.Log("[Coop] scenario: the client changes back to level 1");
                pOLoader.TravelTo(0, CoopGame.StartTileX, CoopGame.StartTileY);
            }
        }

        // An open tile with open tiles all round it, nearest the middle of the level's map.
        private static bool fOpenTile(UWLevelLoader pOLoader, int piLevel, out int piX, out int piY)
        {
            piX = 0;
            piY = 0;

            UWLevel lOLevel = pOLoader.UWDataImporter != null && piLevel < pOLoader.UWDataImporter.Levels.Count ? pOLoader.UWDataImporter.Levels[piLevel] : null;

            if (lOLevel == null)
                return false;

            for (int liRadius = 0; liRadius < UWWorldScale.TilesPerAxis / 2; liRadius++)
            {
                for (int liDy = -liRadius; liDy <= liRadius; liDy++)
                {
                    for (int liDx = -liRadius; liDx <= liRadius; liDx++)
                    {
                        if (Mathf.Max(Mathf.Abs(liDx), Mathf.Abs(liDy)) != liRadius)
                            continue;

                        int liX = UWWorldScale.TilesPerAxis / 2 + liDx;
                        int liY = UWWorldScale.TilesPerAxis / 2 + liDy;
                        bool lbOpen = true;

                        for (int liNy = -1; liNy <= 1 && lbOpen; liNy++)
                        {
                            for (int liNx = -1; liNx <= 1 && lbOpen; liNx++)
                            {
                                UWTile lOTile = lOLevel.GetTile(liX + liNx, liY + liNy);

                                lbOpen = lOTile != null && lOTile.TileType == UWTile.TileTypeEnum.open;
                            }
                        }

                        if (lbOpen)
                        {
                            piX = liX;
                            piY = liY;

                            return true;
                        }
                    }
                }
            }

            return false;
        }

        // Both players go next to the nearest loose item. The client takes it out of the world (what a pickup does to the
        // data) and four seconds later puts a candle on that tile (what a drop does). Both windows log what that tile holds.
        private void fItemScenario(UWLevelLoader pOLoader)
        {
            if (mbNoItem || (!mOSession.IsHost && !CoopSession.CreaturesArePuppets))
                return;

            UWLevel lOLevel = pOLoader.CurrentLevel;

            if (!mbItemChosen)
            {
                Vector3 lOFrom = mOSession.IsHost || !mOSession.HasRemote
                    ? mOSession.LocalFeet
                    : new Vector3(mOSession.Remote.X, mOSession.Remote.Y, mOSession.Remote.Z);
                float lfBest = float.MaxValue;

                for (int liY = 0; liY < UWWorldScale.TilesPerAxis; liY++)
                {
                    for (int liX = 0; liX < UWWorldScale.TilesPerAxis; liX++)
                    {
                        UWTile lOTile = lOLevel.GetTile(liX, liY);

                        if (lOTile == null || lOTile.ObjectsInTile == null)
                            continue;

                        foreach (UWObject lOObject in lOTile.ObjectsInTile)
                        {
                            // A loose thing: not a creature, not a door or a fixture (0x140 and up).
                            if (lOObject == null || lOObject is UWNpc || lOObject.ID == 0 || lOObject.ID >= 0x140)
                                continue;

                            float lfX = UWUnits.SubTileToWorldAxis(liX, 4);
                            float lfZ = UWUnits.SubTileToWorldAxis(liY, 4);
                            float lfDistance = Vector2.Distance(new Vector2(lfX, lfZ), new Vector2(lOFrom.x, lOFrom.z));

                            if (lfDistance < lfBest)
                            {
                                lfBest = lfDistance;
                                miItemTx = liX;
                                miItemTy = liY;
                                miItemKind = lOObject.ID;
                                mOItemAt = new Vector3(lfX, lOFrom.y, lfZ);
                                mbItemChosen = true;
                            }
                        }
                    }
                }

                if (!mbItemChosen)
                {
                    mbNoItem = true;
                    Debug.Log("[Coop] scenario: no loose item on this level");

                    return;
                }

                Debug.Log("[Coop] scenario: target item kind 0x" + miItemKind.ToString("X2") + " ('" + UWText.ObjectName(pOLoader.UWDataImporter, miItemKind)
                    + "') on tile (" + miItemTx + "," + miItemTy + "), " + (lfBest / UWWorldScale.TileSize).ToString("F1") + " tiles from the start");
            }

            // What the tile holds, whenever it changes.
            string lsHolds = fTileHolds(lOLevel);

            if (lsHolds != msItemTileHolds)
            {
                msItemTileHolds = lsHolds;
                Debug.Log("[Coop] tile (" + miItemTx + "," + miItemTy + ") now holds: " + lsHolds);
            }

            if (!mbApproached)
            {
                mbApproached = fApproach(pOLoader, mOItemAt, null, 2, 0);

                return;
            }

            if (!mbShotDone && Time.unscaledTime - mfFacedAt > 0.5f)
                fFace(mOItemAt, "the item");

            if (mOSession.IsHost)
            {
                if (mfItemSeenAt < 0f && mOSession.World.PlacedReceived > 0)
                    mfItemSeenAt = Time.unscaledTime;

                return;
            }

            if (!mbPickedUp && mbFaced && Time.unscaledTime - mfFirstFaceAt > 4f)
            {
                mbPickedUp = true;
                mfPickedAt = Time.unscaledTime;

                UWObject lOItem = null;

                foreach (UWObject lOObject in lOLevel.GetTile(miItemTx, miItemTy).ObjectsInTile)
                {
                    if (lOObject != null && !(lOObject is UWNpc) && lOObject.ID == miItemKind)
                    {
                        lOItem = lOObject;

                        break;
                    }
                }

                Debug.Log("[Coop] scenario: this player picks the item up -> " + (lOItem != null && pOLoader.WorldEdit.Remove(lOItem)));
            }

            if (mbPickedUp && !mbPutDown && Time.unscaledTime - mfPickedAt > 4f)
            {
                mbPutDown = true;
                mfPutAt = Time.unscaledTime;
                Debug.Log("[Coop] scenario: this player puts a candle down -> " + pOLoader.SpawnObjectById(UWObjectIds.Candle, miItemTx, miItemTy, UWWorldEdit.Arrival.PutDown));
            }
        }

        private string fTileHolds(UWLevel pOLevel)
        {
            UWTile lOTile = pOLevel.GetTile(miItemTx, miItemTy);

            if (lOTile == null || lOTile.ObjectsInTile == null)
                return "(no tile)";

            System.Text.StringBuilder lOText = new System.Text.StringBuilder();

            foreach (UWObject lOObject in lOTile.ObjectsInTile)
            {
                if (lOObject == null)
                    continue;

                lOText.Append(lOObject is UWNpc ? "creature " : "0x").Append(lOObject.ID.ToString("X2")).Append("  ");
            }

            return lOText.Length > 0 ? lOText.ToString().Trim() : "nothing";
        }

        // Both players go next to the nearest shut, unlocked door and look at it; the host opens it.
        private void fDoorScenario(UWLevelLoader pOLoader)
        {
            if (mbNoDoor || (!mOSession.IsHost && !CoopSession.CreaturesArePuppets))
                return;

            if (!mbDoorChosen)
            {
                Vector3 lOFrom = mOSession.IsHost || !mOSession.HasRemote
                    ? mOSession.LocalFeet
                    : new Vector3(mOSession.Remote.X, mOSession.Remote.Y, mOSession.Remote.Z);
                float lfBest = float.MaxValue;

                foreach (UWDoor lODoor in UWDoor.All)
                {
                    if (lODoor == null || lODoor.Data == null || !lODoor.IsClosed || lODoor.IsLocked)
                        continue;

                    Vector3 lOAt = lODoor.transform.position;
                    float lfDistance = Vector2.Distance(new Vector2(lOAt.x, lOAt.z), new Vector2(lOFrom.x, lOFrom.z));

                    if (lfDistance < lfBest)
                    {
                        lfBest = lfDistance;
                        mODoor = lODoor;
                    }
                }

                if (mODoor == null)
                {
                    mbNoDoor = true;
                    Debug.Log("[Coop] scenario: no shut, unlocked door on this level");

                    return;
                }

                mbDoorChosen = true;
                mODoorAt = mODoor.transform.position;
                miDoorTileX = mODoor.Data.TileX;
                miDoorTileY = mODoor.Data.TileY;
                Debug.Log("[Coop] scenario: target door (object 0x" + mODoor.Data.ID.ToString("X2") + ") " + (lfBest / UWWorldScale.TileSize).ToString("F1")
                    + " tiles from the start, tile (" + miDoorTileX + "," + miDoorTileY + ")");
            }

            // A teleport rebuilds the level's pictures, and opening a door swaps its object id (open doors are 0x148 and up),
            // so the component is looked up by its tile each time.
            UWDoor lODoorNow = fFindDoor();
            Vector3 lODoorAt = mODoorAt;

            if (!mbApproached)
            {
                mbApproached = fApproach(pOLoader, lODoorAt, lODoorNow != null ? lODoorNow.transform : null, 2, 0, 40f);

                return;
            }

            if (!mbShotDone && Time.unscaledTime - mfFacedAt > 0.5f)
                fFace(lODoorAt + Vector3.up * 20f, "the door");

            // The opener also waits until the other player has been in for a while, so it has picked the same (still shut) door.
            if (mOSession.IsHost != mOOptions.DoorByClient && !mbDoorOpened && mbFaced && Time.unscaledTime - mfFirstFaceAt > 6f && lODoorNow != null
                && mOSession.HasRemote && Time.unscaledTime - mOSession.RemoteSince > 8f)
            {
                mbDoorOpened = true;
                mfDoorOpenedAt = Time.unscaledTime;
                lODoorNow.Open(UWTrapRules.Setter.Thing);
                Debug.Log("[Coop] scenario: this player opens the door (object 0x" + lODoorNow.Data.ID.ToString("X2") + ")");
            }

            // Opened here: the leaf moves, or the object has been replaced by its open kind.
            bool lbOpenHere = lODoorNow != null && (!lODoorNow.IsHeadingClosed || (lODoorNow.Data != null && lODoorNow.Data.ID >= UWObjectIds.FirstOpenDoor));

            if (mOSession.IsHost == mOOptions.DoorByClient && mfDoorSeenOpenAt < 0f && lbOpenHere)
            {
                mfDoorSeenOpenAt = Time.unscaledTime;
                Debug.Log("[Coop] scenario: the door opened in this window (object 0x" + lODoorNow.Data.ID.ToString("X2") + ")");
            }
        }

        private UWDoor fFindDoor()
        {
            foreach (UWDoor lODoor in UWDoor.All)
            {
                if (lODoor != null && lODoor.Data != null && lODoor.Data.TileX == miDoorTileX && lODoor.Data.TileY == miDoorTileY)
                    return lODoor;
            }

            return null;
        }

        // Both players go next to the same creature (nearest to the host) and look at it.
        private void fCreatureScenario(UWLevelLoader pOLoader)
        {
            if (mbNoCreature)
                return;

            // The client waits for the host's creature feed so both see the same creatures.
            if (!mOSession.IsHost && !CoopSession.CreaturesArePuppets)
                return;

            // Fight: the other side stays where it is, so the creature's nearer player is this one.
            if (mOOptions.Fight && StaysPut)
                return;

            if (miTargetIndex < 0)
            {
                Vector3 lOFrom = mOSession.IsHost || !mOSession.HasRemote
                    ? mOSession.LocalFeet
                    : new Vector3(mOSession.Remote.X, mOSession.Remote.Y, mOSession.Remote.Z);
                UWCritter lONearest = null;
                float lfBest = float.MaxValue;

                foreach (UWCritter lOCritter in UWCritter.Active)
                {
                    if (lOCritter.Index <= 1 || lOCritter.Record == null || lOCritter.Record.HitPoints <= 0)
                        continue;

                    // Not the acid slug: it spits from a distance, and the fight is to show blows.
                    if (mOOptions.Fight && (lOCritter.Record.Attitude != UWNpc.AttitudeHostile || lOCritter.Record.ItemId == 0x45))
                        continue;

                    Vector3 lOAt = lOCritter.transform.position;
                    float lfDistance = Vector2.Distance(new Vector2(lOAt.x, lOAt.z), new Vector2(lOFrom.x, lOFrom.z));

                    if (lfDistance < lfBest || (Mathf.Approximately(lfDistance, lfBest) && lOCritter.Index < lONearest.Index))
                    {
                        lfBest = lfDistance;
                        lONearest = lOCritter;
                    }
                }

                if (lONearest == null)
                {
                    mbNoCreature = true;
                    Debug.Log("[Coop] scenario: no creature on this level");

                    return;
                }

                miTargetIndex = lONearest.Index;
                Debug.Log("[Coop] scenario: target creature " + miTargetIndex + " ('" + UWText.ObjectName(pOLoader.UWDataImporter, lONearest.Record.ItemId)
                    + "', object 0x" + lONearest.Record.ItemId.ToString("X2") + ", "
                    + (lfBest / UWWorldScale.TileSize).ToString("F1") + " tiles from the start)");
            }

            UWCritter lOTarget = UWCritter.AtIndex(miTargetIndex);

            if (lOTarget == null)
            {
                if (mbSeenTarget && mfGoneAt < 0f)
                {
                    mfGoneAt = Time.unscaledTime;
                    Debug.Log("[Coop] scenario: creature " + miTargetIndex + " is gone from this window");
                }

                return;
            }

            mbSeenTarget = true;

            Vector3 lOBody = lOTarget.transform.position;

            if (!mbApproached)
            {
                mbApproached = fApproach(pOLoader, lOBody, lOTarget.transform, 2, 0);

                return;
            }

            // The creature moves: keep looking at it until the shot.
            if (!mbShotDone && Time.unscaledTime - mfFacedAt > 0.5f)
                fFace(lOBody + Vector3.up * 20f, "creature " + miTargetIndex);

            // Fight: stay within its reach (a teleport to its tile lands beside it).
            if (mOOptions.Fight && miHits > 0 && Time.unscaledTime >= mfNextClose
                && Vector2.Distance(new Vector2(mOSession.LocalFeet.x, mOSession.LocalFeet.z), new Vector2(lOBody.x, lOBody.z)) > 1.1f * UWWorldScale.TileSize)
            {
                mfNextClose = Time.unscaledTime + 4f;

                UWTilePos lOBeside = UWTileQueries.WorldToTile(lOBody.x, lOBody.z);

                Debug.Log("[Coop] scenario: closing in on creature " + miTargetIndex + " at tile (" + lOBeside.X + "," + lOBeside.Y + ")");
                pOLoader.TeleportTo(pOLoader.CurrentLevelIndex, lOBeside.X, lOBeside.Y);
            }

            if (mOOptions.Fight && mbFaced && !mbShotDone && Time.unscaledTime - mfFirstFaceAt > 6f)
                fSwing(lOTarget);

            // Fight: after a few seconds the client hits it now and then, the way its own attack would (a player's blow
            // through the world's damage routing).
            // The first blow wakes it up; the rest come ten seconds later, so it has time to hit back.
            if (mOOptions.Fight && mbFaced && miHits < (mOOptions.Slay ? 8 : 1) && Time.unscaledTime - mfFirstFaceAt > 4f && Time.unscaledTime >= mfNextHit)
            {
                mfNextHit = Time.unscaledTime + (miHits == 0 ? 10f : 1.5f);
                miHits++;
                Debug.Log("[Coop] scenario: blow " + miHits + " on creature " + miTargetIndex + " (its hit points here: " + lOTarget.Record.HitPoints + ")");
                UWScene.World.Damage(UWWorld.TargetOf(lOTarget, lOTarget.Damageable), UWBlow.PlayerBlow(!mOOptions.Slay ? 1 : miHits == 3 ? 250 : 4));
            }

            // Not before the client has stood in this world for a while: it picks its target from the creatures this window
            // sends (a slow join once found the creature already dead and took another, 2026-12-08).
            if (!mOSession.PartnerInWorld)
                mfPartnerInSince = -1f;
            else if (mfPartnerInSince < 0f)
                mfPartnerInSince = Time.unscaledTime;

            if (mOOptions.Kill && mOSession.IsHost && !mbKilled && mbFaced && Time.unscaledTime - mfFirstFaceAt > 6f
                && mfPartnerInSince >= 0f && Time.unscaledTime - mfPartnerInSince > 6f)
            {
                mbKilled = true;
                mfKilledAt = Time.unscaledTime;

                UWTilePos lOTile = UWTileQueries.WorldToTile(lOBody.x, lOBody.z);
                bool lbKilled = lOTarget.Actor != null && lOTarget.Actor.KillOutright();

                Debug.Log("[Coop] scenario: killed creature " + miTargetIndex + " -> " + lbKilled);

                // Torches around its tile, to prove placed objects reach the other window.
                int[][] lOAround = { new[] { 0, 1 }, new[] { 0, -1 }, new[] { 1, 0 } };

                foreach (int[] lOStep in lOAround)
                {
                    bool lbPlaced = pOLoader.SpawnObjectById(UWObjectIds.Torch, lOTile.X + lOStep[0], lOTile.Y + lOStep[1], UWWorldEdit.Arrival.PutDown);

                    Debug.Log("[Coop] scenario: torch at tile (" + (lOTile.X + lOStep[0]) + "," + (lOTile.Y + lOStep[1]) + ") -> " + lbPlaced);
                }
            }
        }

        // Teleports around the target until nothing solid lies between and it is 1-6 tiles away. True when finished.
        private bool fApproach(UWLevelLoader pOLoader, Vector3 pOTarget, Transform pOIgnore, int piFirstDx, int piFirstDy, float pfStopShort = 0f)
        {
            if (miHop >= 0 && Time.unscaledTime < mfHopCheckAt)
                return false;

            float lfTiles = Vector2.Distance(new Vector2(mOSession.LocalFeet.x, mOSession.LocalFeet.z), new Vector2(pOTarget.x, pOTarget.z)) / UWWorldScale.TileSize;
            bool lbSight = fSight(pOTarget + Vector3.up * 20f, pOIgnore, out string lsBlocker, pfStopShort);

            if (miHop >= 0)
                Debug.Log("[Coop] approach: " + lfTiles.ToString("F1") + " tiles away, " + (lbSight ? "clear line" : "blocked by " + lsBlocker));

            if (lbSight && lfTiles >= 1f && lfTiles <= 6f)
                return true;

            if (miHop + 1 > Hops.Length)
            {
                Debug.Log("[Coop] approach: no spot with a clear line found, giving up");

                return true;
            }

            int liDx = miHop < 0 ? piFirstDx : Hops[miHop][0];
            int liDy = miHop < 0 ? piFirstDy : Hops[miHop][1];
            UWTilePos lOTile = UWTileQueries.WorldToTile(pOTarget.x, pOTarget.z);

            miHop++;
            mOHopFrom = mOSession.LocalFeet;
            mfHopCheckAt = Time.unscaledTime + 1.5f;
            Debug.Log("[Coop] approach: teleport try " + miHop + " to tile (" + (lOTile.X + liDx) + "," + (lOTile.Y + liDy) + ")");
            pOLoader.TeleportTo(pOLoader.CurrentLevelIndex, lOTile.X + liDx, lOTile.Y + liDy);

            return false;
        }

        // pfStopShort: the last stretch before the target is not tested (a door sits inside the wall's own colliders).
        private bool fSight(Vector3 pOTo, Transform pOIgnore, out string psBlocker, float pfStopShort = 0f)
        {
            psBlocker = string.Empty;

            Camera lOCamera = Camera.main;

            if (lOCamera == null)
                return true;

            Vector3 lOFrom = lOCamera.transform.position;
            Vector3 lOEnd = pOTo;

            if (pfStopShort > 0f && Vector3.Distance(lOFrom, pOTo) > pfStopShort + 1f)
                lOEnd = pOTo - ((pOTo - lOFrom).normalized * pfStopShort);

            if (!Physics.Linecast(lOFrom, lOEnd, out RaycastHit lOHit, ~0, QueryTriggerInteraction.Ignore))
                return true;

            if (pOIgnore != null && lOHit.collider.transform.IsChildOf(pOIgnore))
                return true;

            // The player's own capsule is no obstacle.
            if (lOHit.collider.GetComponentInParent<CharacterController>() != null)
                return true;

            psBlocker = lOHit.collider.name;

            return false;
        }

        // Turn the player through the movement: since upstream 0.31 the motion core owns the heading and writes the
        // transform from it, so a turned transform would be overwritten (UWPlayerMovement.SetHeading).
        private void fFace(Vector3 pOTarget, string psWhat)
        {
            Vector3 lOAway = new Vector3(pOTarget.x - mOSession.LocalFeet.x, 0f, pOTarget.z - mOSession.LocalFeet.z);

            if (lOAway.magnitude < UWWorldScale.TileSize * 0.5f || UWScene.Player == null)
                return;

            float lfYaw = Mathf.Atan2(lOAway.x, lOAway.z) * Mathf.Rad2Deg;

            UWPlayerMovement lOMovement = UWScene.Player.GetComponent<UWPlayerMovement>();

            if (lOMovement != null)
                lOMovement.SetHeading(UWHeadings.DegreesToAngleUnits(lfYaw));

            if (!mbFaced)
            {
                mfFirstFaceAt = Time.unscaledTime;
                Debug.Log("[Coop] facing " + psWhat + ": yaw " + lfYaw.ToString("F0") + ", " + (lOAway.magnitude / UWWorldScale.TileSize).ToString("F1") + " tiles away");
            }

            mbFaced = true;
            mOFacedTarget = new Vector3(pOTarget.x, 0f, pOTarget.z);
            mfFacedAt = Time.unscaledTime;
        }

        // ------------------------------------------------------------------ joining and keeping one world

        private int miWorldStep;
        private bool mbCarried;
        private float mfTogetherSince = -1f;
        private int miSummaries;
        private int miSaveStep;
        private float mfSaveStepAt;

        private void fJoinScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.WorldChange && !mOOptions.Carry && !mOOptions.SaveLoad)
                return;

            float lfSince = Time.unscaledTime - mOSession.InGameSince;

            // Host, before the other player comes: a quest flag, a variable, torches by the start, then off to level 2.
            if (mOOptions.WorldChange && mOSession.IsHost)
            {
                if (miWorldStep == 0 && lfSince > 5f)
                {
                    miWorldStep = 1;
                    fSetQuest(5, 1);
                    fSetVariable(10, 7);

                    bool lbA = pOLoader.SpawnObjectById(UWObjectIds.Torch, CoopGame.StartTileX - 1, CoopGame.StartTileY, UWWorldEdit.Arrival.PutDown);
                    bool lbB = pOLoader.SpawnObjectById(UWObjectIds.Torch, CoopGame.StartTileX + 1, CoopGame.StartTileY, UWWorldEdit.Arrival.PutDown);

                    Debug.Log("[Coop] scenario: host set quest flag 5 and variable 10, torches " + lbA + " " + lbB);
                }
                else if (miWorldStep == 1 && lfSince > 7f && fOpenTile(pOLoader, 1, out int liX, out int liY))
                {
                    miWorldStep = 2;
                    Debug.Log("[Coop] scenario: host changes to level 2, tile (" + liX + "," + liY + ")");
                    pOLoader.TravelTo(1, liX, liY);
                }
            }

            // Client, before it has the host's world: something in the backpack and some experience of its own.
            if (mOOptions.Carry && !mOSession.IsHost && !mbCarried && !mOSession.Join.InWorld && lfSince > 1f)
            {
                mbCarried = true;

                UWObject lOItem = null;

                for (int liY = 0; liY < UWWorldScale.TilesPerAxis && lOItem == null; liY++)
                {
                    for (int liX = 0; liX < UWWorldScale.TilesPerAxis && lOItem == null; liX++)
                    {
                        UWTile lOTile = pOLoader.CurrentLevel.GetTile(liX, liY);

                        if (lOTile == null || lOTile.ObjectsInTile == null)
                            continue;

                        foreach (UWObject lOObject in lOTile.ObjectsInTile)
                        {
                            // Something plain to carry: a light, food, a weapon (0x80-0xBF), no container.
                            if (lOObject != null && !(lOObject is UWNpc) && ((lOObject.ID >= 0x90 && lOObject.ID < 0xC0) || (lOObject.ID > 0 && lOObject.ID < 0x20)))
                            {
                                lOItem = lOObject;

                                break;
                            }
                        }
                    }
                }

                bool lbTaken = lOItem != null && pOLoader.WorldEdit.Remove(lOItem) && fTryCarry(lOItem);

                CoopGame.Vitals.ChangeExperience(321, 1);
                Debug.Log("[Coop] scenario: carrying object 0x" + (lOItem != null ? lOItem.ID.ToString("X2") : "--") + " -> " + lbTaken);
                Debug.Log("[Coop] scenario: before joining: " + fSummary(pOLoader));
            }

            // Both, a few seconds after they are in one world: what each sees.
            bool lbTogether = mOSession.IsHost ? mOSession.PartnerInWorld : mOSession.Join.InWorld;

            if (!lbTogether)
            {
                mfTogetherSince = -1f;
            }
            else
            {
                if (mfTogetherSince < 0f)
                    mfTogetherSince = Time.unscaledTime;
                else if (Time.unscaledTime - mfTogetherSince > 6f && miSummaries == mOSession.Join.Joins + mOSession.Join.Sent - 1)
                {
                    miSummaries++;
                    Debug.Log("[Coop] scenario: together (" + miSummaries + "): " + fSummary(pOLoader));
                }
            }

            // Save and load: the host saves into slot 1 (its own save folder in tests), changes the world, loads slot 1.
            if (mOOptions.SaveLoad && mOSession.IsHost && miSummaries >= 1)
            {
                if (miSaveStep == 0)
                {
                    miSaveStep = 1;
                    mfSaveStepAt = Time.unscaledTime;

                    string lsRoot = UnderworldRevisited.UWSettings.Instance.SavegameRoot;

                    // Never into the game's real slots.
                    if (string.IsNullOrEmpty(mOOptions.SavesFolder) || lsRoot == null || !lsRoot.StartsWith(mOOptions.SavesFolder.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                    {
                        Debug.LogWarning("[Coop] scenario: no save folder of this copy's own, not saving (" + lsRoot + ")");
                        miSaveStep = 99;

                        return;
                    }

                    string lsSaved = CoopGame.IsUw2 ? UWWorldViewUw2.Save(1, "coop test") : UWSavegameWriter.Save(1, "coop test");

                    Debug.Log("[Coop] scenario: host saves into slot 1 of " + lsRoot + " -> " + (lsSaved ?? "ok"));
                }
                else if (miSaveStep == 1 && Time.unscaledTime - mfSaveStepAt > 3f)
                {
                    miSaveStep = 2;
                    mfSaveStepAt = Time.unscaledTime;
                    fSetQuest(6, 1);
                    fSetVariable(10, 9);
                    Debug.Log("[Coop] scenario: host changes the world after saving (quest flag 6, variable 10 = 9)");
                }
                else if (miSaveStep == 2 && Time.unscaledTime - mfSaveStepAt > 3f)
                {
                    miSaveStep = 3;
                    Debug.Log("[Coop] scenario: host loads slot 1 -> " + UWGameStart.LoadSlot(UnderworldRevisited.UWSettings.Instance.SavegameRoot, 1));
                }
            }
        }

        // Quest flags, variables and the backpack of the running game: the second game keeps the first two in its player
        // record and the third in its game screen.
        private static UWPlayerFile fRecordUw2 => UWPlayerStore.CurrentFileUw2;

        private static void fSetQuest(int piQuest, int piValue)
        {
            if (CoopGame.IsUw2)
                UWPlayerRecordUw2.SetQuest(fRecordUw2, piQuest, piValue);
            else
                UWQuestFlags.Set(piQuest, piValue);
        }

        private static int fQuest(int piQuest) => CoopGame.IsUw2 ? UWPlayerRecordUw2.GetQuest(fRecordUw2, piQuest) : UWQuestFlags.Get(piQuest);

        private static void fSetVariable(int piVariable, int piValue)
        {
            if (CoopGame.IsUw2)
                UWPlayerRecordUw2.SetNumbered(fRecordUw2, piVariable, piValue);
            else
                UWGameVariables.Set(piVariable, piValue);
        }

        private static int fVariable(int piVariable) => CoopGame.IsUw2 ? UWPlayerRecordUw2.GetNumbered(fRecordUw2, piVariable) : UWGameVariables.Get(piVariable);

        private static bool fTryCarry(UWObject pOObject)
        {
            return CoopGame.IsUw2 ? UWGameScreenUw2.Current.Inventory.TryAddToBackpack(pOObject) : UWScene.Inventory.TryAddToBackpack(pOObject);
        }

        private static UWObject[] fBackpack()
        {
            if (CoopGame.IsUw2)
                return UWGameScreenUw2.Current != null && UWGameScreenUw2.Current.Inventory != null ? UWGameScreenUw2.Current.Inventory.Backpack : null;

            return UWScene.Inventory != null ? UWScene.Inventory.Backpack : null;
        }

        private static string fName(UWLevelLoader pOLoader)
        {
            if (CoopGame.IsUw2)
                return fRecordUw2 != null ? UWPlayerRecordUw2.Name(fRecordUw2) : "?";

            return pOLoader.UWDataImporter != null && pOLoader.UWDataImporter.Session.PlayerState.Record.CharacterUw1 != null ? pOLoader.UWDataImporter.Session.PlayerState.Record.CharacterUw1.Name : "?";
        }

        private static string fSummary(UWLevelLoader pOLoader)
        {
            System.Text.StringBuilder lOCarried = new System.Text.StringBuilder();
            UWObject[] lOBackpack = fBackpack();

            if (lOBackpack != null)
            {
                foreach (UWObject lOObject in lOBackpack)
                {
                    if (lOObject != null)
                        lOCarried.Append("0x").Append(lOObject.ID.ToString("X2")).Append(' ');
                }
            }

            UWTilePos lOTile = UWScene.Player != null ? pOLoader.WorldPositionToTile(UWScene.Player.transform.position) : default;
            int liStartX = CoopGame.StartTileX - 1;
            UWTile lOStart = pOLoader.UWDataImporter.Levels[0].GetTile(liStartX, CoopGame.StartTileY);
            int liTorches = 0;

            foreach (UWObject lOObject in lOStart.ObjectsInTile)
            {
                if (lOObject != null && lOObject.ID == UWObjectIds.Torch)
                    liTorches++;
            }

            return "name '" + fName(pOLoader) + "', male " + !CoopGame.IsFemale + ", experience "
                + (CoopGame.Vitals != null ? CoopGame.Vitals.Experience : -1) + ", backpack [" + lOCarried.ToString().Trim() + "], quest 5=" + fQuest(5)
                + " 6=" + fQuest(6) + ", variable 10=" + fVariable(10) + ", level " + (pOLoader.CurrentLevelIndex + 1)
                + " tile (" + lOTile.X + "," + lOTile.Y + "), torches on level 1 tile (" + liStartX + "," + CoopGame.StartTileY + "): " + liTorches;
        }

        // ------------------------------------------------------------------ map notes and throws

        private int miNoteStep;
        private int miThrows;
        private float mfNextThrow;

        // -coop-notes: counted from when both are in one world, each writes a note on page 1 (the host at 4 s, the client at
        // 7 s), the host erases the client's once it has come (or at 14 s), both log the page at 18 s and open the map. The
        // second game's page holds its own notes too.
        private float mfNoteSince = -1f;

        private void fNoteScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Notes || !mOSession.HelloOk || !mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                mfNoteSince = -1f;

                return;
            }

            if (mfNoteSince < 0f)
                mfNoteSince = Time.unscaledTime;

            float lfSince = Time.unscaledTime - mfNoteSince;
            System.Collections.Generic.List<UWLevel.MapNote> lONotes = pOLoader.UWDataImporter.GetMapNotes(0);

            if (miNoteStep == 0 && lfSince > (mOSession.IsHost ? 4f : 7f))
            {
                miNoteStep = 1;
                lONotes.Add(new UWLevel.MapNote { Text = mOSession.IsHost ? "HOST WAS HERE" : "GUEST WAS HERE", X = 60, Y = mOSession.IsHost ? 150 : 130 });
                Debug.Log("[Coop] scenario: wrote a map note");
            }
            else if (miNoteStep == 1 && mOSession.IsHost && lfSince > 9f && (lONotes.Exists(pONote => pONote.Text == "GUEST WAS HERE") || lfSince > 14f))
            {
                miNoteStep = 2;
                Debug.Log("[Coop] scenario: host erases the client's note -> " + (lONotes.RemoveAll(pONote => pONote.Text == "GUEST WAS HERE") > 0));
                lONotes.Add(new UWLevel.MapNote { Text = "SECOND HOST NOTE", X = 60, Y = 110 });
            }
            else if (miNoteStep >= 1 && miNoteStep < 3 && lfSince > 18f)
            {
                miNoteStep = 3;

                System.Text.StringBuilder lOPage = new System.Text.StringBuilder();

                foreach (UWLevel.MapNote lONote in lONotes)
                    lOPage.Append('[').Append(lONote.Text).Append(" @").Append(lONote.X).Append(',').Append(lONote.Y).Append(']');

                Debug.Log("[Coop] scenario: map page 1 holds " + lOPage);

                if (UWScene.GameUi != null && !CoopGame.IsUw2)
                    Debug.Log("[Coop] scenario: map opened -> " + UWScene.GameUi.Map.ShowMap(0));
            }
        }

        // -coop-throw: from 14 s (the client from 16 s) this player throws a torch toward the other one every 4 s, as the
        // game's throw does (UWMissiles.LaunchFromPlayer).
        private void fThrowScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Throw || !mOSession.HelloOk || !mOSession.PartnerInWorld || !mOSession.Join.InWorld || miThrows >= 3
                || Time.unscaledTime - mOSession.InGameSince < (mOSession.IsHost ? 14f : 16f) || Time.unscaledTime < mfNextThrow)
                return;

            UWObject lOTorch = UWObjectFactory.Create(UWObjectIds.Torch, pOLoader.UWDataImporter);
            UWMissiles lOMissiles = UWMissiles.Ensure(pOLoader);

            if (lOTorch == null || lOMissiles == null)
                return;

            miThrows++;
            mfNextThrow = Time.unscaledTime + 4f;

            Vector3 lOToward = new Vector3(mOSession.Remote.X - mOSession.LocalFeet.x, 0f, mOSession.Remote.Z - mOSession.LocalFeet.z);

            UWMissiles.AimFromDirection(lOToward.normalized, 0xF, out int liHeading, out int _);

            IUWMissileHost lIShooter = CoopGame.IsUw2 ? (IUWMissileHost)UWAttackUw2.Current : UWScene.Interaction;
            bool lbFlies = lOMissiles.LaunchFromPlayer(lOTorch, lOTorch.ID, liHeading, 6, 0xF, UWAttackResolution.NoMissileDamage, UWDamageTypes.Missile, -1,
                lIShooter, 0x28) != null;

            Debug.Log("[Coop] scenario: throw " + miThrows + " toward the other player -> " + lbFlies);
        }

        // ------------------------------------------------------------------ object numbers

        private int miSlotStep;
        private float mfSlotSince = -1f;
        private UWObject mOSlotItem;

        // -coop-slots: the client takes a loose thing into its backpack; the host then puts a torch down, which takes the
        // number the thing freed there. The client must keep its thing, and the two worlds must agree.
        private void fSlotScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Slots || miSlotStep >= 3 || !mOSession.PartnerInWorld || !mOSession.Join.InWorld)
                return;

            if (mfSlotSince < 0f)
                mfSlotSince = Time.unscaledTime;

            float lfSince = Time.unscaledTime - mfSlotSince;
            UWLevel lOLevel = pOLoader.CurrentLevel;

            if (miSlotStep == 0 && lfSince > 6f)
            {
                miSlotStep = 1;

                if (mOSession.IsHost)
                    return;

                for (int liY = 0; liY < UWWorldScale.TilesPerAxis && mOSlotItem == null; liY++)
                {
                    for (int liX = 0; liX < UWWorldScale.TilesPerAxis && mOSlotItem == null; liX++)
                    {
                        UWTile lOTile = lOLevel.GetTile(liX, liY);

                        if (lOTile == null || lOTile.ObjectsInTile == null)
                            continue;

                        foreach (UWObject lOObject in lOTile.ObjectsInTile)
                        {
                            if (lOObject != null && !(lOObject is UWNpc) && lOObject.ID >= 0x90 && lOObject.ID < 0xC0)
                            {
                                mOSlotItem = lOObject;

                                break;
                            }
                        }
                    }
                }

                if (mOSlotItem == null)
                {
                    Debug.Log("[Coop] scenario: nothing loose to carry");

                    return;
                }

                int liNumber = lOLevel.Masterlist.IndexOf(mOSlotItem);
                bool lbTaken = pOLoader.WorldEdit.Remove(mOSlotItem) && fTryCarry(mOSlotItem);

                Debug.Log("[Coop] scenario: carrying kind 0x" + mOSlotItem.ID.ToString("X2") + " number " + liNumber + " -> " + lbTaken);
            }
            else if (miSlotStep == 1 && lfSince > 11f)
            {
                miSlotStep = 2;

                if (mOSession.IsHost)
                    Debug.Log("[Coop] scenario: host puts a torch down -> " + pOLoader.SpawnObjectById(UWObjectIds.Torch, CoopGame.StartTileX, CoopGame.StartTileY + 1,
                        UWWorldEdit.Arrival.PutDown));
            }
            else if (miSlotStep == 2 && lfSince > 18f)
            {
                miSlotStep = 3;

                System.Text.StringBuilder lOTorches = new System.Text.StringBuilder();

                foreach (UWObject lOObject in lOLevel.GetTile(CoopGame.StartTileX, CoopGame.StartTileY + 1).ObjectsInTile)
                {
                    if (lOObject != null && lOObject.ID == UWObjectIds.Torch)
                        lOTorches.Append(' ').Append(lOLevel.Masterlist.IndexOf(lOObject));
                }

                string lsMine = "-";

                if (!mOSession.IsHost && mOSlotItem != null)
                {
                    bool lbCarried = fBackpack() != null && System.Array.IndexOf(fBackpack(), mOSlotItem) >= 0;
                    bool lbLying = false;

                    foreach (UWTile lOTile in lOLevel.TileData)
                    {
                        if (lOTile != null && lOTile.ObjectsInTile != null && lOTile.ObjectsInTile.Contains(mOSlotItem))
                            lbLying = true;
                    }

                    lsMine = "kind 0x" + mOSlotItem.ID.ToString("X2") + " carried " + lbCarried + ", lying " + lbLying + ", number " + mOSlotItem.SlotIndex;
                }

                Debug.Log("[Coop] scenario: torches on (" + CoopGame.StartTileX + "," + (CoopGame.StartTileY + 1) + ") numbered" + lOTorches + "; my thing: " + lsMine);
            }
        }

        // ------------------------------------------------------------------ levers and switches

        private int miLeverStep;
        private float mfLeverSince = -1f;

        // -coop-lever: 8 s after both are in one world the client uses the level's first lever and first switch the way a
        // player's use does (UWTriggerSystem.TryFireSwitch); at 16 s the host uses the second of each; at 24 s both log
        // what the level looks like. The two lines must match.
        private void fLeverScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Lever || miLeverStep >= 2)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                mfLeverSince = -1f;

                return;
            }

            if (mfLeverSince < 0f)
                mfLeverSince = Time.unscaledTime;

            float lfSince = Time.unscaledTime - mfLeverSince;

            if (miLeverStep == 0 && lfSince > (mOSession.IsHost ? 16f : 8f))
            {
                miLeverStep = 1;

                int liWhich = mOSession.IsHost ? 1 : 0;

                fUse(pOLoader, fNth(pOLoader.CurrentLevel, 0x161, 0x161, liWhich), "lever " + (liWhich + 1));
                fUse(pOLoader, fNth(pOLoader.CurrentLevel, 0x170, 0x17F, liWhich), "switch " + (liWhich + 1));
            }
            else if (miLeverStep == 1 && lfSince > 24f)
            {
                miLeverStep = 2;
                Debug.Log("[Coop] scenario: level state: " + fLevelState(pOLoader.CurrentLevel));
            }
        }

        private static UWObject fNth(UWLevel pOLevel, int piFrom, int piTo, int piWhich)
        {
            int liSeen = 0;

            for (int liAt = 0; liAt < pOLevel.TileData.Length; liAt++)
            {
                UWTile lOTile = pOLevel.TileData[liAt];

                if (lOTile == null || lOTile.ObjectsInTile == null)
                    continue;

                foreach (UWObject lOObject in lOTile.ObjectsInTile)
                {
                    if (lOObject != null && lOObject.ID >= piFrom && lOObject.ID <= piTo && liSeen++ == piWhich)
                        return lOObject;
                }
            }

            return null;
        }

        private static void fUse(UWLevelLoader pOLoader, UWObject pOObject, string psWhat)
        {
            if (pOObject == null)
            {
                Debug.Log("[Coop] scenario: no " + psWhat + " on this level");

                return;
            }

            string lsBefore = "kind 0x" + pOObject.ID.ToString("X2") + " flags " + pOObject.Flags;
            bool lbFired = CoopGame.IsUw2 ? UWTriggerSystem.UseWallControlUw2(pOObject, pOLoader) : UWTriggerSystem.TryFireSwitch(pOObject, pOLoader, UWScene.Interaction);

            Debug.Log("[Coop] scenario: this player uses " + psWhat + " on tile (" + pOObject.TileX + "," + pOObject.TileY + "): " + lsBefore
                + " -> kind 0x" + pOObject.ID.ToString("X2") + " flags " + pOObject.Flags + ", fired " + lbFired);
        }

        // Everything the lever scenario can move, as numbers that must agree between the two windows.
        private static string fLevelState(UWLevel pOLevel)
        {
            long llTiles = 0;
            long llThings = 0;
            int liOpenDoors = 0;

            for (int liAt = 0; liAt < pOLevel.TileData.Length; liAt++)
            {
                UWTile lOTile = pOLevel.TileData[liAt];

                if (lOTile != null)
                    llTiles = (llTiles * 31) + ((int)lOTile.TileType * 100000) + lOTile.FloorHeight + (lOTile.TextureFloor * 7);

                if (lOTile == null || lOTile.ObjectsInTile == null)
                    continue;

                foreach (UWObject lOObject in lOTile.ObjectsInTile)
                {
                    if (lOObject == null)
                        continue;

                    if (lOObject.ID == 0x161 || lOObject.ID == 0x162 || (lOObject.ID & 0x1F0) == 0x170)
                        llThings = (llThings * 31) + (lOObject.ID * 100) + lOObject.Flags;

                    if (lOObject.ID >= UWObjectIds.FirstOpenDoor && lOObject.ID < 0x150)
                        liOpenDoors++;
                }
            }

            long llFlags = 0;

            if (CoopGame.IsUw2)
            {
                // The second game's quests and variables in the record.
                for (int liAt = UWPlayerRecordUw2.QuestsOffset; liAt < UWPlayerRecordUw2.VariablesOffset + 0x200; liAt++)
                    llFlags = (llFlags * 31) + fRecordUw2.Record[liAt];
            }
            else
            {
                for (int liAt = 0; liAt < UWPlayerData.GameVariableCount; liAt++)
                    llFlags = (llFlags * 31) + UWGameVariables.Get(liAt);
            }

            return "tiles " + llTiles + ", levers and switches " + llThings + ", open doors " + liOpenDoors + ", variables " + llFlags;
        }

        // ------------------------------------------------------------------ quests, conversations, travel

        private int miQuestStep;
        private float mfQuestSince = -1f;

        // -coop-quests: 8 s after both are in one world the host sets quest 5 and variable 10 = 7 (second game: X clock 3 =
        // 4 too), the client quest 6 and variable 12 = 5 at the same moment - in the second game quests 4 to 7 share one byte,
        // so both changes must stay. At 16 s both log all of them.
        private void fQuestScenario()
        {
            if (!mOOptions.Quests || miQuestStep >= 2)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                mfQuestSince = -1f;

                return;
            }

            if (mfQuestSince < 0f)
                mfQuestSince = Time.unscaledTime;

            float lfSince = Time.unscaledTime - mfQuestSince;

            if (miQuestStep == 0 && lfSince > 8f)
            {
                miQuestStep = 1;

                if (mOSession.IsHost)
                {
                    fSetQuest(5, 1);
                    fSetVariable(10, 7);

                    if (CoopGame.IsUw2)
                        UWPlayerRecordUw2.SetXClock(fRecordUw2, 3, 4);
                }
                else
                {
                    fSetQuest(6, 1);
                    fSetVariable(12, 5);
                }

                Debug.Log("[Coop] scenario: this player sets " + (mOSession.IsHost ? "quest 5, variable 10 = 7" + (CoopGame.IsUw2 ? ", X clock 3 = 4" : string.Empty)
                    : "quest 6, variable 12 = 5"));
            }
            else if (miQuestStep == 1 && lfSince > 16f)
            {
                miQuestStep = 2;
                Debug.Log("[Coop] scenario: quests 5=" + fQuest(5) + " 6=" + fQuest(6) + ", variables 10=" + fVariable(10) + " 12=" + fVariable(12)
                    + (CoopGame.IsUw2 ? ", X clock 3=" + UWPlayerRecordUw2.XClock(fRecordUw2, 3) + ", time of day " + UWPlayerRecordUw2.XClock(fRecordUw2, 0) : string.Empty));
            }
        }

        private int miTalkStep;
        private int miTalkApplied;
        private float mfTalkSince = -1f;
        private float mfTalkAt;
        private UWNpc mOTalkPartner;

        // -coop-talk: 8 s after both are in one world the client talks to the nearest creature that has a conversation (the
        // game's own talk); 4 s later it gives it a torch the way a trade does and ends the talk. Both log that creature and
        // a hash of the conversation's memory once it is over (the host when the news came).
        private void fTalkScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Talk || miTalkStep >= 3 || pOLoader == null || pOLoader.CurrentLevel == null)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                mfTalkSince = -1f;

                return;
            }

            if (mfTalkSince < 0f)
                mfTalkSince = Time.unscaledTime;

            float lfSince = Time.unscaledTime - mfTalkSince;
            UWLevel lOLevel = pOLoader.CurrentLevel;

            if (mOSession.IsHost)
            {
                // 2 s after each conversation the client reports (the client may skip some that end at once).
                if (mOSession.Talk.Applied != miTalkApplied)
                {
                    miTalkApplied = mOSession.Talk.Applied;
                    miTalkStep = 1;
                    mfTalkAt = Time.unscaledTime;
                }
                else if (miTalkStep == 1 && Time.unscaledTime - mfTalkAt > 2f)
                {
                    miTalkStep = 0;
                    fLogTalk(pOLoader, mOSession.Talk.LastSlot, mOSession.Talk.LastCreature);
                }

                return;
            }

            if (miTalkStep == 0 && lfSince > 8f && Time.unscaledTime - mfTalkAt > 1f)
            {
                miTalkStep = 1;
                mfTalkAt = Time.unscaledTime;
                mOTalkPartner = null;

                float lfBest = float.MaxValue;

                foreach (UWCritter lOCritter in UWCritter.Active)
                {
                    UWNpc lONpc = lOCritter != null && lOCritter.Record != null ? lOCritter.Record.Npc : null;

                    if (lONpc == null || lONpc.NPCwhoami == 0 || lONpc.NPCwhoami >= 0xF0 || lONpc.NPCAttitude == 0 || mOTalkTried.Contains(lONpc)
                        || pOLoader.UWDataImporter.Conversations == null || pOLoader.UWDataImporter.Conversations.GetConversation(lONpc.NPCwhoami) == null)
                        continue;

                    float lfFar = Vector3.Distance(lOCritter.transform.position, mOSession.LocalFeet);

                    if (lfFar < lfBest)
                    {
                        lfBest = lfFar;
                        mOTalkPartner = lONpc;
                    }
                }

                if (mOTalkPartner == null || mOTalkTried.Count >= 8)
                {
                    Debug.Log("[Coop] scenario: nobody to talk to on this level");
                    miTalkStep = 3;

                    return;
                }

                mOTalkTried.Add(mOTalkPartner);

                int liSentBefore = mOSession.Talk.Sent;

                if (CoopGame.IsUw2)
                {
                    if (UWGameScreenUw2.Current != null && pOLoader.TryGetEntity(mOTalkPartner, out UWEntityInfo lOEntity))
                        UWGameScreenUw2.Current.TalkTo(lOEntity);
                }
                else if (UWScene.Interaction != null)
                {
                    UWScene.Interaction.TryTalkToNpcData(mOTalkPartner);
                }

                Debug.Log("[Coop] scenario: the client talks to creature " + lOLevel.Masterlist.IndexOf(mOTalkPartner) + " (whoami " + mOTalkPartner.NPCwhoami + ", "
                    + lfBest.ToString("F1") + " away) -> " + (CoopGame.IsTalking ? "talking" : "no conversation"));

                // A script that says its piece and ends without waiting for an answer (already sent): nothing to trade
                // in, so the next one.
                if (mOSession.Talk.Sent != liSentBefore || !CoopGame.IsTalking)
                {
                    Debug.Log("[Coop] scenario: that conversation ended by itself at once; the next creature");
                    fCloseTalk();
                    miTalkStep = 0;
                }
            }
            else if (miTalkStep == 1 && !mbTalkShot && Time.unscaledTime - mfTalkAt > 3f)
            {
                mbTalkShot = true;
                fNamedShot("talk");
            }
            else if (miTalkStep == 1 && Time.unscaledTime - mfTalkAt > 4f)
            {
                miTalkStep = 2;
                mfTalkAt = Time.unscaledTime;

                // As a trade's npc_inv_add: a new thing at the head of the partner's chain, with a number of its own.
                UWObject lOTorch = UWObjectFactory.Create(UWObjectIds.Torch, pOLoader.UWDataImporter);

                mOTalkPartner.EnsureContentsLoaded(lOLevel.Masterlist);

                if (lOTorch != null && mOTalkPartner.Contents != null)
                {
                    lOTorch.WasSpawned = true;
                    lOTorch.SlotIndex = lOLevel.TakeStaticSlot();
                    lOTorch.Link = 0;
                    mOTalkPartner.Contents.Insert(0, lOTorch);
                }

                bool lbWas = CoopGame.IsTalking;

                fCloseTalk();
                Debug.Log("[Coop] scenario: the client gave a torch and ended the talk (was talking " + lbWas + ", now " + CoopGame.IsTalking + ")");
            }
            else if (miTalkStep == 2 && Time.unscaledTime - mfTalkAt > 4f)
            {
                miTalkStep = 3;
                fLogTalk(pOLoader, mOSession.Talk.LastSlot, lOLevel.Masterlist.IndexOf(mOTalkPartner));
            }
        }

        private readonly HashSet<UWNpc> mOTalkTried = new HashSet<UWNpc>();
        private bool mbTalkShot;

        // The conversation screen shuts the way the game shuts it (the session aborts, which ends it).
        private static void fCloseTalk()
        {
            if (CoopGame.IsUw2)
            {
                System.Reflection.MethodInfo lOClose = typeof(UWConversationScreenUw2).GetMethod("fClose",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

                if (UWConversationScreenUw2.Current != null && lOClose != null && UWConversationScreenUw2.IsOpen)
                    lOClose.Invoke(UWConversationScreenUw2.Current, null);
            }
            else if (UWScene.ConversationController != null && UWConversationController.IsAnyOpen)
            {
                UWScene.ConversationController.Close();
            }
        }

        private static void fLogTalk(UWLevelLoader pOLoader, int piSlot, int piCreature)
        {
            UWLevel lOLevel = pOLoader.CurrentLevel;
            UWNpc lONpc = piCreature > 1 && piCreature < lOLevel.Masterlist.Count ? lOLevel.Masterlist[piCreature] as UWNpc : null;
            int[] liWords = piSlot >= 0 && pOLoader.UWDataImporter.ConversationGlobals != null ? pOLoader.UWDataImporter.ConversationGlobals.GetWords(piSlot) : null;
            uint luHash = 2166136261;

            if (liWords != null)
            {
                foreach (int liWord in liWords)
                    luHash = (luHash ^ (uint)liWord) * 16777619;
            }

            Debug.Log("[Coop] scenario: talk: creature " + piCreature + ": " + (lONpc != null ? CoopTalk.Describe(lONpc) : "not here")
                + "; memory of conversation " + piSlot + " " + (liWords != null ? liWords.Length + " words, hash " + luHash.ToString("x8") : "none"));
        }

        private int miTravelStep;
        private float mfTravelSince = -1f;

        // -coop-travel (second game): 10 s after both are in one world the host takes the blackrock gem's first facet as the
        // gem's trip does (black_gem_trip: the world marked visited, then the teleport to the Prison Tower's first level).
        // The client follows by itself; 6 s after both stand there both log the level and the worlds visited.
        private void fTravelScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Travel || miTravelStep >= 2 || !CoopGame.IsUw2 || pOLoader == null || fRecordUw2 == null)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                mfTravelSince = -1f;

                return;
            }

            if (mfTravelSince < 0f)
                mfTravelSince = Time.unscaledTime;

            const int PrisonTowerIndex = 8;

            // -coop-gate-refuse: the client said not yet; both have to still stand on the level they were on. Ask again 6 s later.
            if (mOOptions.GateRefuse && miTravelStep == 1 && mOSession.IsHost && mfTravelRetryAt < 0f && mOSession.LevelGate.Refused > miTravelRefusedSeen)
            {
                miTravelRefusedSeen = mOSession.LevelGate.Refused;
                Debug.Log("[Coop] scenario: travel: refused - the host is on level " + (pOLoader.CurrentLevelIndex + 1) + ", the other player on level "
                    + (mOSession.Remote.Level + 1) + " (both must be on level 1)");
                mfTravelRetryAt = Time.unscaledTime + 6f;
            }

            if (mfTravelRetryAt >= 0f && Time.unscaledTime > mfTravelRetryAt)
            {
                mfTravelRetryAt = -1f;
                miTravelStep = 0;
                mfTravelSince = Time.unscaledTime - 11f;
            }

            if (miTravelStep == 0 && mOSession.IsHost && Time.unscaledTime - mfTravelSince > 10f)
            {
                miTravelStep = 1;
                fRecordUw2.Record[UWPlayerRecordUw2.WorldsVisitedOffset] |= 1;

                UWWorld lOWorld = UWWorld.Of(pOLoader);

                if (lOWorld != null)
                    lOWorld.TeleportSecondGame(UWTeleportUw2.FromWord(PrisonTowerIndex + 1, 0x21, 0x20, 0x38));

                Debug.Log("[Coop] scenario: the host takes the gem to the Prison Tower");

                return;
            }

            if (pOLoader.CurrentLevelIndex != PrisonTowerIndex || !mOSession.HasRemote || mOSession.Remote.Level != PrisonTowerIndex)
            {
                mfTravelBoth = -1f;

                return;
            }

            if (mfTravelBoth < 0f)
            {
                mfTravelBoth = Time.unscaledTime;
            }
            else if (Time.unscaledTime - mfTravelBoth > 6f)
            {
                miTravelStep = 2;
                Debug.Log("[Coop] scenario: travel: on level " + (pOLoader.CurrentLevelIndex + 1) + " with the other player, the Prison Tower visited "
                    + ((fRecordUw2.Record[UWPlayerRecordUw2.WorldsVisitedOffset] & 1) != 0));
            }
        }

        private float mfTravelBoth = -1f;
        private float mfTravelRetryAt = -1f;
        private int miTravelRefusedSeen;

        private int miPartyStep;
        private float mfPartySince = -1f;
        private float mfPartyAt;

        // -coop-party: 8 s after both are in one world the host takes a longsword into its weapon hand, goes to fight, drops
        // to 60 % of its health and is poisoned; 4 s later both log the other player as their panel has them, the client
        // with the card shown as with the pointer on the face; the shots follow 3 s later (fShot).
        private void fPartyScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Party || miPartyStep >= 2 || pOLoader.CurrentLevel == null)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                mfPartySince = -1f;

                return;
            }

            if (mfPartySince < 0f)
                mfPartySince = Time.unscaledTime;

            if (miPartyStep == 0 && Time.unscaledTime - mfPartySince > 8f)
            {
                miPartyStep = 1;
                mfPartyAt = Time.unscaledTime;

                if (mOSession.IsHost)
                    fArmAndHurt(pOLoader);
            }
            else if (miPartyStep == 1 && Time.unscaledTime - mfPartyAt > 4f)
            {
                miPartyStep = 2;
                mfPartyAt = Time.unscaledTime;

                if (!mOSession.IsHost)
                    CoopPartyPanel.CardForTest = true;

                // Where the panel's place comes from (the 'layout' scenario writes a moved one into the copies' settings).
                Debug.Log("[Coop] scenario: party: modern " + UWModernUi.IsActive + ", preset " + UWModernLayout.Preset + ", layout of game "
                    + UWUserSettings.LayoutGame + ", own layout '" + UWUserSettings.ModernLayout + "'");

                CoopProtocol.Pose lOPose = mOSession.Remote;

                Debug.Log("[Coop] scenario: party: " + mOSession.PeerName + (mOSession.HasRemote ? " has face " + lOPose.Portrait + ", class " + lOPose.CharacterClass
                    + " level " + lOPose.CharacterLevel + ", in hand 0x" + lOPose.Weapon.ToString("X2") + ", fighting " + lOPose.WeaponDrawn + ", health "
                    + lOPose.HitPoints + "/" + lOPose.MaxHitPoints + ", poisoned " + lOPose.Poisoned + ", mana " + lOPose.Mana + "/" + lOPose.MaxMana : " sends no pose"));
            }
        }

        // A longsword in the weapon hand (made as a trade makes things: a number of its own among the static slots), the
        // fight command, 60 % of the health and a poisoning of 3.
        private static void fArmAndHurt(UWLevelLoader pOLoader)
        {
            const int Longsword = 0x05;
            UWInventoryModel lOInventory = CoopGame.WeaponHand(out UWArmorItemMap.BodySlot leSlot);
            UWObject lOSword = UWObjectFactory.Create(Longsword, pOLoader.UWDataImporter);
            bool lbHeld = false;

            if (lOInventory != null && lOSword != null)
            {
                lOSword.WasSpawned = true;
                lOSword.SlotIndex = pOLoader.CurrentLevel.TakeStaticSlot();
                lOSword.Link = 0;
                lbHeld = lOInventory.TryEquip(lOSword, leSlot, out UWObject _);
            }

            if (CoopGame.IsUw2)
            {
                System.Reflection.PropertyInfo lOCommand = typeof(UWGameScreenUw2).GetProperty("Command", BindingFlags.Static | BindingFlags.Public);

                if (lOCommand != null && lOCommand.GetSetMethod(true) != null)
                    lOCommand.GetSetMethod(true).Invoke(null, new object[] { UWGameScreenUw2.CommandEnum.Fight });
            }
            else if (UWScene.Interaction != null)
            {
                UWScene.Interaction.IsCombatModeActive = true;
            }

            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (lOVitals != null)
                lOVitals.ApplyConversationValues(lOVitals.Hunger, Mathf.Max(1, lOVitals.MaxHP * 6 / 10), lOVitals.CurrentMana, 3);

            Debug.Log("[Coop] scenario: the host holds a longsword (" + lbHeld + "), fights (" + CoopGame.WeaponDrawn + "), health "
                + (lOVitals != null ? lOVitals.CurrentHP + "/" + lOVitals.MaxHP + ", poison " + lOVitals.Poison : "?") + ", in hand 0x" + CoopGame.WeaponInHand.ToString("X2"));
        }

        private int miRestStep;
        private float mfRestSince = -1f;
        private float mfRestAt;
        private float mfQuestionSeen = -1f;
        private int miQuestions;

        // -coop-rest: 8 s after both are in one world each player drops to half its health (and has seen every dream, so no
        // cutscene comes); 10 s in the client asks to sleep the way the sleep key does. The host answers its first question
        // "not yet" and its second "sleep", 1.5 s after each comes; the client asks again 6 s after the first. 4 s after the
        // night (or 30 s after the first ask) both log what they had; the shots follow 2 s later (fShot).
        private void fRestScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Rest || miRestStep >= 4 || pOLoader.CurrentLevel == null)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld || !mOSession.HasRemote)
            {
                if (miRestStep == 0)
                    mfRestSince = -1f;

                return;
            }

            if (mfRestSince < 0f)
                mfRestSince = Time.unscaledTime;

            CoopRest lORest = mOSession.Rest;

            // The host: each question answered 1.5 s after it came, not yet and then sleep.
            if (mOSession.IsHost && lORest.QuestionOpen)
            {
                if (mfQuestionSeen < 0f)
                    mfQuestionSeen = Time.unscaledTime;
                else if (Time.unscaledTime - mfQuestionSeen > 1.5f)
                {
                    miQuestions++;
                    mfQuestionSeen = -1f;
                    Debug.Log("[Coop] scenario: rest: the host answers question " + miQuestions + " with " + (miQuestions >= 2 ? "sleep" : "not yet"));
                    lORest.Choose(mOSession, miQuestions >= 2);
                }
            }

            if (miRestStep == 0 && Time.unscaledTime - mfRestSince > 8f)
            {
                miRestStep = 1;
                mfRestAt = Time.unscaledTime;
                fTiredAndHurt();
            }
            else if (miRestStep == 1 && Time.unscaledTime - mfRestAt > 2f)
            {
                miRestStep = 2;
                mfRestAt = Time.unscaledTime;

                if (!mOSession.IsHost)
                {
                    Debug.Log("[Coop] scenario: rest: the client asks to sleep (would refuse: " + CoopRest.Refusal(pOLoader) + ")");
                    CoopGame.Camp(false);
                }
            }
            else if (miRestStep == 2 && Time.unscaledTime - mfRestAt > 6f)
            {
                miRestStep = 3;
                mfRestAt = Time.unscaledTime;

                if (!mOSession.IsHost)
                {
                    Debug.Log("[Coop] scenario: rest: the client asks again (last answer " + lORest.LastAnswer + ")");
                    CoopGame.Camp(false);
                }
            }
            else if (miRestStep == 3 && (lORest.NightsTogether > 0 ? Time.unscaledTime - mfRestAt > 4f && mOSession.InGame : Time.unscaledTime - mfRestAt > 24f))
            {
                miRestStep = 4;
                mfRestAt = Time.unscaledTime;

                UWPlayerVitals lOVitals = CoopGame.Vitals;

                Debug.Log("[Coop] scenario: rest: not yet heard " + (mOSession.IsHost ? miQuestions >= 1 : mbHeardNotYet)
                    + ", nights together " + lORest.NightsTogether + ", health " + lORest.LastHealthBefore + "->" + lORest.LastHealthAfter
                    + " (now " + (lOVitals != null ? lOVitals.CurrentHP + "/" + lOVitals.MaxHP : "?") + "), interrupted " + lORest.LastInterrupted
                    + ", the other's health " + mOSession.Remote.HitPoints + "/" + mOSession.Remote.MaxHitPoints
                    + (mOSession.IsHost ? string.Empty : ", the host's clock taken " + lORest.LastClockTaken));
            }

            if (!mOSession.IsHost && lORest.LastAnswer == CoopRest.Answer.NotYet)
                mbHeardNotYet = true;
        }

        private bool mbHeardNotYet;

        private int miSpawnStep;
        private float mfSpawnSince = -1f;
        private float mfSpawnAt;

        // -coop-spawn: 8 s after both are in one world the host makes a creature as a create-object trap does - a copy of a
        // living creature of the level, put at its template's spot (UWLevelLoader.PutAtTemplatePosition), with a slot of its
        // own; 8 s later the client logs how many it made and what the last creature check found missing.
        private void fSpawnScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Spawn || miSpawnStep >= 2 || pOLoader.CurrentLevel == null)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld || !mOSession.HasRemote)
            {
                if (miSpawnStep == 0)
                    mfSpawnSince = -1f;

                return;
            }

            if (mfSpawnSince < 0f)
                mfSpawnSince = Time.unscaledTime;

            if (miSpawnStep == 0 && Time.unscaledTime - mfSpawnSince > 8f)
            {
                miSpawnStep = 1;
                mfSpawnAt = Time.unscaledTime;

                if (mOSession.IsHost)
                    fMakeACreature(pOLoader);
            }
            else if (miSpawnStep == 1 && Time.unscaledTime - mfSpawnAt > 8f)
            {
                miSpawnStep = 2;

                if (!mOSession.IsHost)
                    Debug.Log("[Coop] scenario: spawn: made here " + mOSession.Creatures.PuppetsMade + ", missing at the last check " + mOSession.Creatures.LastMissing
                        + ", checks " + mOSession.Creatures.Checked);
            }
        }

        // -coop-map: 8 s after both stand on one level the client opens its map of the level (the second game's as its
        // minimap's click opens it, or the map screen itself when no map is carried); 2 s later it logs the square the
        // host's mark is drawn on and the square the host stands on. The shot follows.
        private int miMapStep;
        private float mfMapSince = -1f;
        private float mfMapAt;

        private void fMapScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Map || mOSession.IsHost || miMapStep >= 2)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld || mOSession.Remote.Level != pOLoader.CurrentLevelIndex)
            {
                if (miMapStep == 0)
                    mfMapSince = -1f;

                return;
            }

            if (mfMapSince < 0f)
                mfMapSince = Time.unscaledTime;

            if (miMapStep == 0 && Time.unscaledTime - mfMapSince > 8f)
            {
                miMapStep = 1;
                mfMapAt = Time.unscaledTime;
                Debug.Log("[Coop] scenario: map: opened -> " + fOpenMap(pOLoader) + ", showing level " + CoopGame.MapLevelShown);
            }
            else if (miMapStep == 1 && Time.unscaledTime - mfMapAt > 2f)
            {
                miMapStep = 2;
                mfMapAt = Time.unscaledTime;

                UWTilePos lOAt = UWTileQueries.WorldToTile(mOSession.Remote.X, mOSession.Remote.Z);

                Debug.Log("[Coop] scenario: map: " + mOSession.PeerName + " is marked on square " + mOSession.Hud.MapMarkTileX + "/" + mOSession.Hud.MapMarkTileY
                    + ", stands on " + lOAt.X + "/" + lOAt.Y + " (level " + mOSession.Remote.Level + ", the map shows " + CoopGame.MapLevelShown + ")");
            }
        }

        // -coop-call: 8 s after both stand in one world the host calls out, at 9 s again (too soon: not sent) and at 12 s;
        // at 16 s the client logs how many calls it heard and the last one's words.
        private int miCallStep;
        private float mfCallSince = -1f;

        private void fCallScenario()
        {
            if (!mOOptions.Call || miCallStep >= 4)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                if (miCallStep == 0)
                    mfCallSince = -1f;

                return;
            }

            if (mfCallSince < 0f)
                mfCallSince = Time.unscaledTime;

            float lfSince = Time.unscaledTime - mfCallSince;

            if (miCallStep == 0 && lfSince > 8f)
            {
                miCallStep = 1;

                if (mOSession.IsHost)
                    Debug.Log("[Coop] scenario: call: first call sent " + mOSession.Call.Send(mOSession));
            }
            else if (miCallStep == 1 && lfSince > 9f)
            {
                miCallStep = 2;

                if (mOSession.IsHost)
                    Debug.Log("[Coop] scenario: call: second call (too soon) sent " + mOSession.Call.Send(mOSession));
            }
            else if (miCallStep == 2 && lfSince > 12f)
            {
                miCallStep = 3;

                if (mOSession.IsHost)
                    Debug.Log("[Coop] scenario: call: third call sent " + mOSession.Call.Send(mOSession));
            }
            else if (miCallStep == 3 && lfSince > 16f)
            {
                miCallStep = 4;

                if (!mOSession.IsHost)
                    Debug.Log("[Coop] scenario: call: heard " + mOSession.Call.Heard + ", the last: " + mOSession.Call.LastHeard
                        + " (the host stands " + ((mOSession.Remote.X - mOSession.LocalFeet.x) / UWWorldScale.TileSize).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " squares east, "
                        + ((mOSession.Remote.Z - mOSession.LocalFeet.z) / UWWorldScale.TileSize).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " north)"
                        + "; flare: " + (mOSession.Hud.Flare != null ? mOSession.Hud.Flare.Frames + " frames, the last \"" + mOSession.Hud.Flare.LastText + "\" "
                        + (mOSession.Hud.Flare.LastInView ? "over them" : "at the edge") : "none"));
                else
                    Debug.Log("[Coop] scenario: call: sent " + mOSession.Call.Sent);
            }
        }

        // -coop-goto: the client logs how far it stands from the host, types /goto 10 s after both stand on one level and
        // logs the distance again 4 s later.
        private int miGotoStep;
        private float mfGotoSince = -1f;
        private float mfGotoAt;

        private void fGotoScenario()
        {
            if (!mOOptions.Goto || mOSession.IsHost || miGotoStep >= 2 || mOSession.Loader == null)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld || mOSession.Remote.Level != mOSession.Loader.CurrentLevelIndex)
            {
                if (miGotoStep == 0)
                    mfGotoSince = -1f;

                return;
            }

            if (mfGotoSince < 0f)
                mfGotoSince = Time.unscaledTime;

            if (miGotoStep == 0 && Time.unscaledTime - mfGotoSince > 10f)
            {
                miGotoStep = 1;
                mfGotoAt = Time.unscaledTime;
                Debug.Log("[Coop] scenario: goto: " + fSquaresToRemote().ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " squares from " + mOSession.PeerName + " before");
                mOSession.Say("/goto");
            }
            else if (miGotoStep == 1 && Time.unscaledTime - mfGotoAt > 4f)
            {
                miGotoStep = 2;
                mfGotoAt = Time.unscaledTime;
                Debug.Log("[Coop] scenario: goto: " + mOSession.Gotos + " goto, now " + fSquaresToRemote().ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                    + " squares from " + mOSession.PeerName);
            }
        }

        private float fSquaresToRemote()
        {
            Vector3 lOHere = mOSession.LocalFeet;

            return Vector2.Distance(new Vector2(lOHere.x, lOHere.z), new Vector2(mOSession.Remote.X, mOSession.Remote.Z)) / UWWorldScale.TileSize;
        }

        // -coop-follow on a test run (client): 25 s after both stand on one level it logs how often it was pulled to the host
        // and answered the host's questions by itself, and how far it stands from the host.
        private float mfFollowSince = -1f;
        private bool mbFollowLogged;

        private void fFollowReport()
        {
            if (mOOptions.Follow == CoopOptions.FollowMode.No || !mOOptions.AutoStart || mOSession.IsHost || mbFollowLogged || mOSession.Loader == null)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld || mOSession.Remote.Level != mOSession.Loader.CurrentLevelIndex)
            {
                mfFollowSince = -1f;

                return;
            }

            if (mfFollowSince < 0f)
                mfFollowSince = Time.unscaledTime;

            if (Time.unscaledTime - mfFollowSince < 30f)
                return;

            mbFollowLogged = true;
            Debug.Log("[Coop] scenario: follow: pulled " + mOSession.Follow.Pulled + ", answered yes " + mOSession.Follow.Answered + ", now "
                + fSquaresToRemote().ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " squares from " + mOSession.PeerName
                + " (" + mOOptions.Follow + ", tether " + mOOptions.TetherSquares + ")");
        }

        // -coop-solid: 10 s after both stand on one level (the client a square from the host, facing it: -coop-tele 1,0
        // -coop-face) the client takes four of the game's easy steps forward, half a square each, 0.6 s apart, and logs how
        // many the game refused and whether it still stands in front of the host - a step into the host must be refused.
        private int miSolidStep = -1;
        private float mfSolidSince = -1f;
        private float mfNextSolid;
        private int miSolidTaken;
        private int miSolidRefused;

        private void fSolidScenario()
        {
            if (!mOOptions.Solid || mOSession.IsHost || miSolidStep >= 5 || mOSession.Loader == null || UWScene.Player == null)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld || mOSession.Remote.Level != mOSession.Loader.CurrentLevelIndex)
            {
                if (miSolidStep < 0)
                    mfSolidSince = -1f;

                return;
            }

            if (mfSolidSince < 0f)
                mfSolidSince = Time.unscaledTime;

            if (Time.unscaledTime - mfSolidSince < 10f || Time.unscaledTime < mfNextSolid)
                return;

            mfNextSolid = Time.unscaledTime + 0.6f;

            System.Globalization.CultureInfo lOInv = System.Globalization.CultureInfo.InvariantCulture;

            if (miSolidStep < 0)
            {
                UWMotionHost lOHost = UWMotionHost.Ensure(mOSession.Loader);

                Debug.Log("[Coop] scenario: solid: " + fSquaresToRemote().ToString("F2", lOInv) + " squares from " + mOSession.PeerName
                    + " before, the adventurer's radius " + (lOHost != null ? (lOHost.Entry(UWObjectMechanics.AdventurerObjectId).Radius & 7).ToString() : "?")
                    + " eighths");
                miSolidStep = 0;

                return;
            }

            if (miSolidStep < 4)
            {
                UWPlayerMovement lOMovement = UWScene.Player.GetComponent<UWPlayerMovement>();

                if (lOMovement != null && lOMovement.TryEasyMovement(UWEasyMovement.CommandStepForward))
                    miSolidTaken++;
                else
                    miSolidRefused++;

                Debug.Log("[Coop] scenario: solid: step " + (miSolidStep + 1) + ", " + fSquaresToRemote().ToString("F2", lOInv) + " squares from "
                    + mOSession.PeerName);
                miSolidStep++;

                return;
            }

            miSolidStep = 5;

            Transform lOMe = UWScene.Player.transform;
            Vector3 lOToHost = new Vector3(mOSession.Remote.X, lOMe.position.y, mOSession.Remote.Z) - lOMe.position;
            bool lbInFront = Vector3.Dot(lOMe.forward, lOToHost) > 0f;

            Debug.Log("[Coop] scenario: solid: " + miSolidTaken + " steps taken, " + miSolidRefused + " refused, now "
                + fSquaresToRemote().ToString("F2", lOInv) + " squares from " + mOSession.PeerName + ", in front: " + (lbInFront ? "yes" : "no")
                + "; the scans met " + mOSession.PeerName + " " + mOSession.Solid.Met + " times, the closest " + mOSession.Solid.Closest + " eighths");
        }

        // -coop-bring: 10 s after both stand on one level the host types /bring; the client's question is shot after 1.5 s and
        // answered Go; 4 s later the client logs how far it stands from the host, the host what the answer was.
        private int miBringStep;
        private float mfBringSince = -1f;
        private float mfBringAt;
        private float mfBringQuestionAt = -1f;

        private void fBringScenario()
        {
            if (!mOOptions.Bring || miBringStep >= 3 || mOSession.Loader == null)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld || mOSession.Remote.Level != mOSession.Loader.CurrentLevelIndex)
            {
                if (miBringStep == 0)
                    mfBringSince = -1f;

                return;
            }

            if (mfBringSince < 0f)
                mfBringSince = Time.unscaledTime;

            if (mOSession.Bring.QuestionOpen && mfBringQuestionAt < 0f)
                mfBringQuestionAt = Time.unscaledTime;

            if (miBringStep == 0 && Time.unscaledTime - mfBringSince > mOOptions.BringAfter)
            {
                miBringStep = 1;
                mfBringAt = Time.unscaledTime;

                if (mOSession.IsHost)
                    mOSession.Say("/bring");
            }
            else if (miBringStep == 1)
            {
                bool lbShotTaken = mbShotDone || string.IsNullOrEmpty(mOOptions.ShotPath);

                if (!mOSession.IsHost && mOSession.Bring.QuestionOpen && lbShotTaken && Time.unscaledTime - mfBringQuestionAt > 2f)
                {
                    Debug.Log("[Coop] scenario: bring: " + fSquaresToRemote().ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " squares from " + mOSession.PeerName
                        + " before, answered go " + mOSession.Bring.Choose(mOSession, true));
                    miBringStep = 2;
                    mfBringAt = Time.unscaledTime;
                }
                else if (mOSession.IsHost && Time.unscaledTime - mfBringAt > 8f)
                {
                    miBringStep = 2;
                    mfBringAt = Time.unscaledTime;
                }
            }
            else if (miBringStep == 2 && Time.unscaledTime - mfBringAt > 4f)
            {
                miBringStep = 3;

                if (mOSession.IsHost)
                    Debug.Log("[Coop] scenario: bring: " + mOSession.PeerName + " answered " + mOSession.Bring.LastAnswer);
                else
                    Debug.Log("[Coop] scenario: bring: brought " + mOSession.Bring.Brought + ", now " + fSquaresToRemote().ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                        + " squares from " + mOSession.PeerName);
            }
        }

        // -coop-coopsave: 10 s after both stand in one world the host saves into slot 2 of its own test folder (never the game's
        // real slots); the client's question is shot after 1.5 s and answered Save; 4 s later both log the outcome.
        private int miCoopSaveStep;
        private float mfCoopSaveSince = -1f;
        private float mfCoopSaveAt;
        private float mfCoopSaveQuestionAt = -1f;

        private void fCoopSaveScenario()
        {
            if (!mOOptions.CoopSave || miCoopSaveStep >= 3)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                if (miCoopSaveStep == 0)
                    mfCoopSaveSince = -1f;

                return;
            }

            if (mfCoopSaveSince < 0f)
                mfCoopSaveSince = Time.unscaledTime;

            if (mOSession.Save.QuestionOpen && mfCoopSaveQuestionAt < 0f)
                mfCoopSaveQuestionAt = Time.unscaledTime;

            string lsRoot = UnderworldRevisited.UWSettings.Instance != null ? UnderworldRevisited.UWSettings.Instance.SavegameRoot : null;

            if (miCoopSaveStep == 0 && Time.unscaledTime - mfCoopSaveSince > 10f)
            {
                miCoopSaveStep = 1;
                mfCoopSaveAt = Time.unscaledTime;

                // Never into the game's real slots: on both sides the run must have a save folder of its own.
                if (string.IsNullOrEmpty(mOOptions.SavesFolder) || lsRoot == null || !lsRoot.StartsWith(mOOptions.SavesFolder.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                {
                    Debug.LogWarning("[Coop] scenario: coopsave: no save folder of this copy's own (" + lsRoot + "), stopping");
                    miCoopSaveStep = 99;

                    return;
                }

                if (mOSession.IsHost)
                    Debug.Log("[Coop] scenario: coopsave: host saves into slot 2 -> " + (CoopGame.SaveSlot(2, "coop save test") ?? "ok"));
            }
            else if (miCoopSaveStep == 1)
            {
                bool lbShotTaken = mbShotDone || string.IsNullOrEmpty(mOOptions.ShotPath);

                if (!mOSession.IsHost && mOSession.Save.QuestionOpen && lbShotTaken && Time.unscaledTime - mfCoopSaveQuestionAt > 2f)
                {
                    Debug.Log("[Coop] scenario: coopsave: answered save " + mOSession.Save.Choose(mOSession, true));
                    miCoopSaveStep = 2;
                    mfCoopSaveAt = Time.unscaledTime;
                }
                else if (mOSession.IsHost && Time.unscaledTime - mfCoopSaveAt > 8f)
                {
                    miCoopSaveStep = 2;
                    mfCoopSaveAt = Time.unscaledTime;
                }
            }
            else if (miCoopSaveStep == 2 && Time.unscaledTime - mfCoopSaveAt > 4f)
            {
                miCoopSaveStep = 3;

                if (mOSession.IsHost)
                {
                    Debug.Log("[Coop] scenario: coopsave: the host heard '" + mOSession.Save.LastHeard + "'");
                }
                else
                {
                    string lsSlot = lsRoot != null ? UWSavegameSlots.GetSlotPath(lsRoot, 2) : null;
                    bool lbThere = lsSlot != null && System.IO.File.Exists(System.IO.Path.Combine(lsSlot, "PLAYER.DAT"));

                    Debug.Log("[Coop] scenario: coopsave: saved here " + mOSession.Save.SavedHere + ", slot 2 holds a PLAYER.DAT " + lbThere + " (" + lsSlot + ")");
                }
            }
        }

        // -coop-rules (client): 8 s after both stand in one world, a plain hit of 10 through the game's damage pipeline, as
        // a trap's would land; logs the host's dials and what it took.
        private bool mbRulesDone;
        private float mfRulesSince = -1f;

        private void fRulesScenario()
        {
            if (!mOOptions.Rules || mbRulesDone || mOSession.IsHost)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                mfRulesSince = -1f;

                return;
            }

            if (mfRulesSince < 0f)
                mfRulesSince = Time.unscaledTime;

            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (Time.unscaledTime - mfRulesSince < 8f || lOVitals == null)
                return;

            mbRulesDone = true;

            int liBefore = lOVitals.CurrentHP;
            UWDamageOutcome lOOutcome = UWDamagePipeline.Apply(lOVitals, UWDamageRequest.Plain(10, 0));

            Debug.Log("[Coop] scenario: rules: " + mOSession.Rules.Describe() + "; a hit of 10 took " + (liBefore - lOVitals.CurrentHP)
                + " hit points (" + liBefore + " -> " + lOVitals.CurrentHP + "; " + lOOutcome + ")");
        }

        // -coop-menu (host): 10 s after both stand in one world the host takes the options panel's own hold on the game
        // clock, as opening the panel does; 2 s later it logs whether the world still runs, then lets go.
        private int miMenuStep;
        private float mfMenuSince = -1f;
        private float mfMenuAt;

        private void fMenuScenario()
        {
            if (!mOOptions.Menu || !mOSession.IsHost || miMenuStep >= 2)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                if (miMenuStep == 0)
                    mfMenuSince = -1f;

                return;
            }

            if (mfMenuSince < 0f)
                mfMenuSince = Time.unscaledTime;

            if (miMenuStep == 0 && Time.unscaledTime - mfMenuSince > 10f)
            {
                miMenuStep = 1;
                mfMenuAt = Time.unscaledTime;
                UWGameClock.Hold(UWGameClock.OptionsHold);
            }
            else if (miMenuStep == 1 && Time.unscaledTime - mfMenuAt > 2f)
            {
                miMenuStep = 2;
                Debug.Log("[Coop] scenario: menu: an options hold stands (" + UWGameClock.HoldsText + "), the world runs: time scale "
                    + Time.timeScale.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ", held " + UWGameClock.IsHeld);
                UWGameClock.Release(UWGameClock.OptionsHold);
            }
        }

        // A tap of the space bar, put to the input system as a keyboard's; it is let go the next time.
        private static void fTapSpace(UWIntroPlayer pOIntro)
        {
            UnityEngine.InputSystem.Keyboard lOKeys = UnityEngine.InputSystem.Keyboard.current
                ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();

            UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
            Debug.Log("[Coop] autostart: tapping a key at a video");
            pOIntro.StartCoroutine(fTap(lOKeys));
        }

        private static System.Collections.IEnumerator fTap(UnityEngine.InputSystem.Keyboard pOKeys)
        {
            yield return null;

            UnityEngine.InputSystem.InputSystem.QueueStateEvent(pOKeys,
                new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.Space));

            yield return null;
            yield return null;

            UnityEngine.InputSystem.InputSystem.QueueStateEvent(pOKeys, new UnityEngine.InputSystem.LowLevel.KeyboardState());
        }

        // A shot next to -coop-shot's, PATH_<suffix>.png; pbNow: without a window drawn at once (CoopShot).
        private void fNamedShot(string psSuffix, bool pbNow = false)
        {
            if (string.IsNullOrEmpty(mOOptions.ShotPath))
                return;

            string lsPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(mOOptions.ShotPath) ?? string.Empty,
                System.IO.Path.GetFileNameWithoutExtension(mOOptions.ShotPath) + "_" + psSuffix + System.IO.Path.GetExtension(mOOptions.ShotPath));

            CoopShot.Take(lsPath, pbNow);
            Debug.Log("[Coop] screenshot requested: " + lsPath);
        }

        // -coop-warm (host; the warm light mod, Assets/WarmLight): 6 s after both stand in one world a lit torch goes on the
        // floor of the square ahead (the game's own put-down); from 3 s later the warmth steps 0, 50 and 100 %, 2 s apart, a
        // shot 1.5 s after each (the lights are built anew on each change). The warmth the copy had is put back at the end.
        private int miWarmStep;
        private float mfWarmSince = -1f;
        private float mfWarmAt;
        private float mfWarmBefore;

        private void fWarmScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Warm || !mOSession.IsHost || miWarmStep >= 8)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                if (miWarmStep == 0)
                    mfWarmSince = -1f;

                return;
            }

            if (mfWarmSince < 0f)
                mfWarmSince = Time.unscaledTime;

            float lfNow = Time.unscaledTime;

            if (miWarmStep == 0)
            {
                if (lfNow - mfWarmSince < 6f)
                    return;

                Camera lOCamera = Camera.main;
                Vector3 lOAhead = lOCamera != null ? lOCamera.transform.forward : Vector3.forward;

                lOAhead.y = 0f;
                lOAhead = lOAhead.sqrMagnitude > 0.0001f ? lOAhead.normalized : Vector3.forward;

                Vector2Int lOTile = UWOwnTile.TileOf(mOSession.LocalFeet + (lOAhead * UWWorldScale.TileSize));

                mfWarmBefore = UWWarmLight.Warmth;
                Debug.Log("[Coop] scenario: warm: a lit torch on square (" + lOTile.x + "," + lOTile.y + ") -> "
                    + pOLoader.SpawnObjectById(UWObjectIds.Torch + UWObjectIds.LitLightOffset, lOTile.x, lOTile.y, UWWorldEdit.Arrival.PutDown)
                    + "; graphics " + UWGraphicsDetail.Mode + ", warmth was " + Mathf.RoundToInt(mfWarmBefore * 100f) + " %");
                miWarmStep = 1;
                mfWarmAt = lfNow + 3f;

                return;
            }

            if (lfNow < mfWarmAt)
                return;

            // Odd steps set the warmth, even steps take the shot.
            int liShot = (miWarmStep - 1) / 2;
            float lfWarmth = liShot * 0.5f;

            if (miWarmStep == 7)
            {
                UWWarmLight.Warmth = mfWarmBefore;
                Debug.Log("[Coop] scenario: warm: done, warmth back to " + Mathf.RoundToInt(mfWarmBefore * 100f) + " %");
                miWarmStep = 8;

                return;
            }

            if (miWarmStep % 2 == 1)
            {
                UWWarmLight.Warmth = lfWarmth;
                mfWarmAt = lfNow + 1.5f;
            }
            else
            {
                Debug.Log("[Coop] scenario: warm: warmth " + Mathf.RoundToInt(UWWarmLight.Warmth * 100f) + " %, version " + UWWarmLight.Version);
                fNamedShot("warm" + Mathf.RoundToInt(lfWarmth * 100f));
                mfWarmAt = lfNow + 0.5f;
            }

            miWarmStep++;
        }

        // -coop-effects (host; the game font menus mod, Assets/GameFontMenus): 8 s after both stand in one world the effects
        // window opens as the Graphics window's button opens it; 2 s later the log says how many of the port's texts are in
        // the game's font and a shot is taken (PATH_effects.png). Then, 2 s apart, the graphics, sound, gameplay and Network
        // windows each open and are shot (PATH_graphics.png, _sound, _gameplay, _network).
        private int miEffectsStep;
        private float mfEffectsSince = -1f;
        private float mfEffectsAt;

        private void fEffectsScenario()
        {
            if (!mOOptions.Effects || !mOSession.IsHost || miEffectsStep >= 10)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                if (miEffectsStep == 0)
                    mfEffectsSince = -1f;

                return;
            }

            if (mfEffectsSince < 0f)
                mfEffectsSince = Time.unscaledTime;

            if (miEffectsStep == 0 && Time.unscaledTime - mfEffectsSince > 8f)
            {
                miEffectsStep = 1;
                mfEffectsAt = Time.unscaledTime;

                // The bar shows over an in-game menu only: the options first, as F1 (or the modern game menu) opens them.
                if (UWModernUi.IsActive && UWModernHud.Instance != null)
                    UWModernHud.Instance.Menu.ToggleMenu();
                else if (CoopGame.IsUw2)
                    UWGameScreenUw2.Current?.OpenOptions();
                else
                    UWScene.GameUi?.Classic.Options.OpenByKey();

                UWSetupMenu.OpenEffectsWindow();
                Debug.Log("[Coop] scenario: effects: the options and the effects window open");
            }
            else if (miEffectsStep == 1 && Time.unscaledTime - mfEffectsAt > 2f)
            {
                miEffectsStep = 2;
                Debug.Log("[Coop] scenario: effects: " + UWGameFontMenus.GameFontTexts + " of the port's texts in the game's font, "
                    + UWGameFontMenus.PortFontTexts + " in the port's; light warmth " + Mathf.RoundToInt(UWWarmLight.Warmth * 100f) + " %");

                // The port's font switches are held to the game's font: the classic texts' (the key F's) asked on, and the
                // modern interface's face (the test copy's settings ask for the port's font, InterfaceFont 0).
                UWTextLabel.UseModernFont = true;
                Debug.Log("[Coop] scenario: effects: classic texts in the port's font " + UWTextLabel.UseModernFont + " (asked True), modern interface face "
                    + UWUiFonts.Face + " (setting " + UWUserSettings.InterfaceFont + ")");
                fNamedShot("effects");
                mfEffectsAt = Time.unscaledTime;
            }
            else if (miEffectsStep == 2 && Time.unscaledTime - mfEffectsAt > 2f)
            {
                // The graphics window (the perfect pixel ratios row).
                miEffectsStep = 3;
                mfEffectsAt = Time.unscaledTime;
                UWSetupMenu.OpenGraphicsWindow();
                Debug.Log("[Coop] scenario: effects: the graphics window opened");
            }
            else if (miEffectsStep == 3 && Time.unscaledTime - mfEffectsAt > 2f)
            {
                miEffectsStep = 4;
                fNamedShot("graphics");
                mfEffectsAt = Time.unscaledTime;
            }
            else if (miEffectsStep == 4 && Time.unscaledTime - mfEffectsAt > 2f)
            {
                // The Sound window (the ambient beds' rows).
                miEffectsStep = 5;
                mfEffectsAt = Time.unscaledTime;
                UWSetupMenu.OpenModWindow(true);
            }
            else if (miEffectsStep == 5 && Time.unscaledTime - mfEffectsAt > 2f)
            {
                miEffectsStep = 6;
                mfEffectsAt = Time.unscaledTime;
                fNamedShot("sound");
            }
            else if (miEffectsStep == 6 && Time.unscaledTime - mfEffectsAt > 2f)
            {
                // The Gameplay window (arrow recovery and the held shield).
                miEffectsStep = 7;
                mfEffectsAt = Time.unscaledTime;
                UWSetupMenu.OpenModWindow(false);
            }
            else if (miEffectsStep == 7 && Time.unscaledTime - mfEffectsAt > 2f)
            {
                miEffectsStep = 8;
                mfEffectsAt = Time.unscaledTime;
                fNamedShot("gameplay");
            }
            else if (miEffectsStep == 8 && Time.unscaledTime - mfEffectsAt > 2f)
            {
                // The Network window (the status text that left the view; the bar item is in co-op launches only).
                miEffectsStep = 9;
                mfEffectsAt = Time.unscaledTime;
                UWSetupMenu.OpenNetworkWindow();
                Debug.Log("[Coop] scenario: effects: the network window opened (network text in the view " + CoopNetworkInfo.InView + ", asked False)");
            }
            else if (miEffectsStep == 9 && Time.unscaledTime - mfEffectsAt > 2f)
            {
                miEffectsStep = 10;
                fNamedShot("network");
            }
        }

        // -coop-music (host; the combat music mod, Assets/CombatMusic): 6 s after both stand in one world the weapon is drawn
        // and the player is hurt for the music (a fight's requests, through the game's own music director) with combat music
        // off - the piece must stay; 2 s later the same with combat music on - a combat theme must come; 2 s later combat
        // music off again - the fight theme must give way. The player's choice is put back at the end.
        private int miMusicStep;
        private float mfMusicSince = -1f;
        private float mfMusicAt;
        private bool mbMusicBefore;
        private readonly int[] miMusicThemes = new int[4];

        // -coop-portraits (client). At the creation's portrait question: the grid by the Portrait button, the first named
        // face chosen. In the game, 8 s after the join: the appearance screen, Portrait, the grid at the top and at the
        // bottom, the last face, Done - a step every 1.5 s. The host must draw the guest's look with that portrait.
        private int miPortraitStep = -1;
        private float mfNextPortraitStep;
        private string msCreationPortrait = "none";
        private string msWentBack;

        private bool mbDwarfEyeLogged;
        private bool mbWarningRefused;
        private bool mbRaceLogged;

        // -coop-goblin / -coop-trilkhai in the game: what the race can and cannot do, checked where it plays.
        private float mfRaceHandsAt;

        // -coop-stand: to the square, turned, and shot once the view has settled.
        private float mfStandShotAt;
        private bool mbStood;

        private void fStandScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.HasStand || !mOSession.InGame || Time.unscaledTime - mOSession.InGameSince < 8f)
                return;

            // With -coop-level the square is one of that level: first there.
            if (!mbStood && mOOptions.Level > 0 && !fOnTestLevel(pOLoader))
                return;

            if (!mbStood)
            {
                mbStood = true;
                pOLoader.TeleportTo(pOLoader.CurrentLevelIndex, mOOptions.StandX, mOOptions.StandY);
                mfStandShotAt = Time.unscaledTime + 4f;

                return;
            }

            if (mfStandShotAt <= 0f)
                return;

            UWPlayerMovement lOMovement = UWScene.Player != null ? UWScene.Player.GetComponent<UWPlayerMovement>() : null;

            if (lOMovement != null)
                lOMovement.SetHeading(UWHeadings.DegreesToAngleUnits(mOOptions.StandYaw));

            if (Time.unscaledTime < mfStandShotAt)
                return;

            mfStandShotAt = 0f;
            Debug.Log("[Coop] scenario: stand: on level " + (pOLoader.CurrentLevelIndex + 1) + " at " + mOSession.LocalFeet);
            fNamedShot("stand", true);
        }

        private void fRaceScenario()
        {
            fSwipeCheck();

            // The first-person hands: the weapon hand drawn (the fight stance), shot a few seconds later.
            if (mfRaceHandsAt > 0f && Time.unscaledTime >= mfRaceHandsAt)
            {
                mfRaceHandsAt = 0f;
                fNamedShot("hands");
                Debug.Log("[Coop] scenario: races: the fight stance shot");

                return;
            }

            if (mOOptions.Race < CoopLook.RaceGoblin || mbRaceLogged || Time.unscaledTime - mOSession.InGameSince < 10f || !mOSession.HelloOk)
                return;

            mbRaceLogged = true;

            byte lyRace = CoopRaces.Local;
            bool lbTrilkhai = lyRace == CoopLook.RaceTrilkhai;
            UWInventoryModel lOInventory = CoopGame.WeaponHand(out UWArmorItemMap.BodySlot leHand);
            bool lbArmour = CoopRaces.CannotEquip(new UWObject(0x20), UWArmorItemMap.BodySlot.Helmet);
            bool lbWeapon = lOInventory != null && !lOInventory.Fits(new UWObject(0x01), leHand);
            float lfSpeed = UWCoopHooks.SpeedFactor != null ? UWCoopHooks.SpeedFactor() : 1f;
            float lfJump = UWCoopHooks.JumpFactor != null ? UWCoopHooks.JumpFactor() : 1f;
            int liBite = UWCoopHooks.UnarmedBonus != null ? UWCoopHooks.UnarmedBonus() : 0;
            int liVitality = UWCoopHooks.MaxHealthBonus != null ? UWCoopHooks.MaxHealthBonus() : 0;
            UWDataImport.DataImport lOData = mOSession.Loader != null ? mOSession.Loader.UWDataImporter : null;
            List<CoopLook.Choice> lOChoices = CoopLook.Choices(lOData, CoopGame.IsUw2, lyRace);
            int liFaces = CoopPortraits.All(lOData, CoopGame.IsUw2, lyRace).Count;
            UWDataImport.DataImport lOOtherData = CoopOtherGame.Data;
            Debug.Log("[Coop] scenario: races: the other game's data " + (lOOtherData != null) + ", its GHED 1 " + (lOOtherData != null && lOOtherData.Textures != null
                && lOOtherData.Textures.Find(UWTexture.TextureTypes.GHED, 1) != null) + ", its GHED 0x15 " + (lOOtherData != null && lOOtherData.Textures != null
                && lOOtherData.Textures.Find(UWTexture.TextureTypes.GHED, 0x15) != null) + ", this game's GHED 0x15 " + (lOData != null && lOData.Textures != null
                && lOData.Textures.Find(UWTexture.TextureTypes.GHED, 0x15) != null));
            bool lbTalk = lbTrilkhai && CoopRaces.TalkRefused();
            bool lbOk = lbArmour && lbWeapon == lbTrilkhai && (lbTrilkhai ? lfSpeed > 1f && lfJump > 1f && liBite > 0 && CoopRaces.HidesHands && lbTalk
                : lfSpeed == 1f && lfJump == 1f && liBite == 0 && !CoopRaces.HidesHands && CoopRaces.GreenHands)
                && liVitality == CoopRaces.Vitality[lyRace] && lOChoices.Count > 0 && liFaces > 0;

            Debug.Log("[Coop] scenario: races: " + CoopRaces.Name(lyRace).ToLowerInvariant() + " checks " + (lbOk ? "ok" : "FAILED") + ": plays as " + mOSession.LocalLook.Describe()
                + "; armour refused " + lbArmour + ", a weapon in the hand refused " + lbWeapon + "; speed x" + lfSpeed.ToString("F2") + ", jump x" + lfJump.ToString("F2")
                + ", bite +" + liBite + ", vitality +" + liVitality + " (maximum " + (CoopGame.Vitals != null ? CoopGame.Vitals.MaxHP : -1) + "); hands hidden "
                + CoopRaces.HidesHands + ", green " + CoopRaces.GreenHands + "; talk refused " + lbTalk + "; " + lOChoices.Count + " figures ("
                + (lOChoices.Count > 0 ? lOChoices[0].Name : "none") + "), " + liFaces + " faces; the paperdoll shows the figure " + CoopBodies.ShowsFigure
                + "; eye raise " + UWCoopHooks.EyeRaise.ToString("F2"));
            fNamedShot("race");

            if (lbTrilkhai)
                fGrowthCheck(lbOk);

            // The stance: UW1 its combat mode, UW2 the game's own Fight command.
            if (CoopGame.IsUw2)
            {
                System.Reflection.PropertyInfo lOCommand = typeof(UWGameScreenUw2).GetProperty("Command", BindingFlags.Static | BindingFlags.Public);

                if (lOCommand != null && lOCommand.GetSetMethod(true) != null)
                    lOCommand.GetSetMethod(true).Invoke(null, new object[] { UWGameScreenUw2.CommandEnum.Fight });
            }
            else if (UWScene.Interaction != null)
            {
                UWScene.Interaction.IsCombatModeActive = true;
            }

            mfRaceHandsAt = Time.unscaledTime + 3f;

            if (lbTrilkhai)
                mfSwipeAt = Time.unscaledTime + 6f;
        }

        private float mfSwipeAt;
        private float mfVanityAt;
        private int miVanityStep;
        private float mfVanityBodyYaw;
        private float mfVanityViewYaw;

        // -coop-trilkhai, after the claws: the vanity camera out (the figure shown, the camera away from the body, no hands),
        // moved round the player (who must not turn), shots, and put away again.
        private void fVanityStep()
        {
            CoopVanity lOVanity = mOSession.GetComponent<CoopVanity>();
            Camera lOCamera = Camera.main;

            if (lOVanity == null || lOCamera == null)
                return;

            if (miVanityStep == 0)
            {
                lOVanity.Toggle();
            }
            else if (miVanityStep == 1)
            {
                CoopAvatar lOFigure = CoopVanity.Figure;
                Camera lOView = CoopVanity.ViewOr(lOCamera);
                bool lbOk = CoopVanity.IsOn && lOFigure != null && lOFigure.IsShown && lOView != lOCamera && CoopVanity.Away >= 20f && CoopRaces.HidesHands;

                Debug.Log("[Coop] scenario: races: vanity " + (lbOk ? "ok" : "FAILED") + ": on " + CoopVanity.IsOn + ", "
                    + CoopVanity.Away.ToString("F0") + " units away, figure " + (lOFigure != null ? lOFigure.Describe() : "none"));
                fNamedShot("vanity", true);
                UWCoopHooks.PlayerSwing?.Invoke(0);
            }
            else if (miVanityStep == 2)
            {
                fNamedShot("vanity_swing", true);
                mfVanityBodyYaw = lOCamera.transform.eulerAngles.y;
                mfVanityViewYaw = CoopVanity.ViewOr(lOCamera).transform.eulerAngles.y;
                CoopVanity.Orbit(110f, -10f);
            }
            else if (miVanityStep == 3)
            {
                float lfRound = Mathf.DeltaAngle(mfVanityViewYaw, CoopVanity.ViewOr(lOCamera).transform.eulerAngles.y);
                float lfTurned = Mathf.DeltaAngle(mfVanityBodyYaw, lOCamera.transform.eulerAngles.y);
                float lfFrom = Vector3.Distance(CoopVanity.ViewOr(lOCamera).transform.position, lOCamera.transform.position);

                Debug.Log("[Coop] scenario: races: vanity orbit " + (Mathf.Abs(lfRound - 110f) < 3f && Mathf.Abs(lfTurned) < 1f && lfFrom < 70f ? "ok" : "FAILED")
                    + ": camera round " + lfRound.ToString("F0") + " degrees, player turned " + lfTurned.ToString("F0") + ", " + lfFrom.ToString("F0") + " units from the eyes");
                fNamedShot("vanity_orbit", true);
                lOVanity.Toggle();
            }
            else if (miVanityStep == 4)
            {
                Debug.Log("[Coop] scenario: races: vanity " + (!CoopVanity.IsOn && CoopVanity.Figure == null && CoopVanity.ViewOr(lOCamera) == lOCamera
                    ? "put away ok" : "put away FAILED"));
            }

            if (++miVanityStep < 5)
                mfVanityAt = Time.unscaledTime + (miVanityStep == 2 ? 0.2f : miVanityStep > 2 ? 1f : 2f);
        }
        private float mfSwipeShotAt;

        // -coop-trilkhai: a swing through the game's own hook shows the claws; a shot while they are up, and gone after.
        private void fSwipeCheck()
        {
            if (mfSwipeAt > 0f && Time.unscaledTime >= mfSwipeAt)
            {
                mfSwipeAt = 0f;

                int liBefore = CoopSwipe.Played;

                UWCoopHooks.PlayerSwing?.Invoke(0);
                Debug.Log("[Coop] scenario: races: swipe " + (CoopSwipe.Played == liBefore + 1 && CoopSwipe.IsShowing ? "ok" : "FAILED")
                    + ": shown " + CoopSwipe.IsShowing);
                mfSwipeShotAt = Time.unscaledTime + 0.12f;
            }
            else if (mfSwipeShotAt > 0f && Time.unscaledTime >= mfSwipeShotAt)
            {
                mfSwipeShotAt = 0f;
                fNamedShot("swipe", true);
                mfVanityAt = Time.unscaledTime + 2f;
            }
            else if (mfVanityAt > 0f && Time.unscaledTime >= mfVanityAt)
            {
                mfVanityAt = 0f;
                fVanityStep();
            }
        }

        // -coop-dwarf in the game (the mountain folk's own copy): the look it plays in and its eye, once it stands still in
        // the world (the camera's height above the body's origin against the game's).
        private void fDwarfScenario()
        {
            fWornStep();

            if (!mOOptions.Dwarf || mbDwarfEyeLogged || Time.unscaledTime - mOSession.InGameSince < 10f || !mOSession.HelloOk)
                return;

            mbDwarfEyeLogged = true;

            Camera lOCamera = Camera.main;
            string lsCamera = lOCamera != null && lOCamera.transform.parent != null
                ? "camera " + (lOCamera.transform.position.y - lOCamera.transform.parent.position.y).ToString("F2") + " above the body's origin"
                : "no camera";

            Debug.Log("[Coop] scenario: dwarf: plays as " + mOSession.LocalLook.Describe() + "; eye raise " + UWCoopHooks.EyeRaise.ToString("F2")
                + " on the game's view " + CoopEye.GameView.ToString("F2") + ", " + lsCamera + "; the paperdoll shows the figure " + CoopBodies.ShowsFigure);
            fNamedShot("paperdoll");
            mfWornAt = Time.unscaledTime + 2f;
        }

        private float mfWornAt;
        private int miWornStep;

        // Then it puts on a piece for each place of the body and opens its paperdoll (the pieces beside the figure,
        // CoopBodies.Worn): a shot "worn", then it takes the boots off by a click on their picture beside the feet.
        private void fWornStep()
        {
            if (mfWornAt <= 0f || Time.unscaledTime < mfWornAt)
                return;

            UWLevelLoader lOLoader = mOSession.Loader;
            UWInventoryModel lOInventory = CoopGame.WeaponHand(out UWArmorItemMap.BodySlot _);

            if (lOLoader == null || lOInventory == null)
                return;

            switch (miWornStep++)
            {
                case 0:
                    // Leather cap, chest, gloves, leggings, boots (OBJECTS.GR / COMOBJ numbers 0x20 on).
                    fPutOn(lOLoader, lOInventory, 0x2C, UWArmorItemMap.BodySlot.Helmet);
                    fPutOn(lOLoader, lOInventory, 0x20, UWArmorItemMap.BodySlot.Chest);
                    fPutOn(lOLoader, lOInventory, 0x26, UWArmorItemMap.BodySlot.Gloves);
                    fPutOn(lOLoader, lOInventory, 0x23, UWArmorItemMap.BodySlot.Legs);
                    fPutOn(lOLoader, lOInventory, 0x29, UWArmorItemMap.BodySlot.Boots);
                    // And what the slots on that side hold, for the pieces to keep clear of: a longsword, a ring, a shield.
                    fPutOn(lOLoader, lOInventory, 0x05, UWArmorItemMap.BodySlot.RightHandSlot);
                    fPutOn(lOLoader, lOInventory, 0x36, UWArmorItemMap.BodySlot.RightRing);
                    fPutOn(lOLoader, lOInventory, 0x3C, UWArmorItemMap.BodySlot.RightOffHandSlot);

                    if (UWModernPanel.Instance != null && UWModernUi.IsActive && !UWModernLayout.IsClassic)
                        UWModernPanel.Instance.Open(UWModernPanel.TabEnum.Character);

                    mfWornAt = Time.unscaledTime + 1.5f;
                    break;
                case 1:
                    fNamedShot("worn");
                    mfWornAt = Time.unscaledTime + 1f;
                    break;
                default:
                    var lOWorn = CoopBodies.Worn(lOLoader.UWDataImporter.Textures, lOInventory.GetEquipped,
                        CoopGame.IsUw2 ? UWPaperdollGeometry.Uw2 : UWPaperdollGeometry.Uw1);
                    string lsWorn = "";

                    foreach (CoopBodies.WornPiece lOPiece in lOWorn)
                    {
                        Vector2 lOMiddle = lOPiece.Hit.center;

                        lsWorn += (lsWorn.Length > 0 ? ", " : "") + lOPiece.Slot + " at " + lOPiece.Hit.x.ToString("F1") + "," + lOPiece.Hit.y.ToString("F1")
                            + " " + lOPiece.Hit.width + "x" + lOPiece.Hit.height + " (a click there: " + CoopBodies.WornAt(lOMiddle.x, lOMiddle.y) + ")";
                    }

                    Debug.Log("[Coop] scenario: dwarf: worn beside the figure: " + lOWorn.Count + " pieces: " + lsWorn);
                    Debug.Log("[Coop] scenario: dwarf: a click on each drawn piece takes: " + fWornClicks());
                    mfWornAt = 0f;
                    break;
            }
        }

        // What the paperdoll on the screen takes a click on the middle of each drawn piece for (the pages' own lookups).
        private static string fWornClicks()
        {
            const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            string lsTaken = "";

            void fAsk(string psPage, object pOPage, string psImages, System.Func<Vector2, string> pFTaken)
            {
                if (pOPage == null || !(pOPage.GetType().GetField(psImages, Hidden)?.GetValue(pOPage) is UnityEngine.UI.Graphic[] lOImages))
                    return;

                string lsPage = "";
                Vector3[] lOCorners = new Vector3[4];

                foreach (UnityEngine.UI.Graphic lOImage in lOImages)
                {
                    if (lOImage == null || !lOImage.isActiveAndEnabled)
                        continue;

                    lOImage.rectTransform.GetWorldCorners(lOCorners);

                    Canvas lOCanvas = lOImage.canvas;
                    Vector2 lOMiddle = RectTransformUtility.WorldToScreenPoint(
                        lOCanvas == null || lOCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : lOCanvas.worldCamera,
                        (lOCorners[0] + lOCorners[2]) * 0.5f);

                    lsPage += (lsPage.Length > 0 ? " " : "") + pFTaken(lOMiddle);
                }

                if (lsPage.Length > 0)
                    lsTaken += (lsTaken.Length > 0 ? "; " : "") + psPage + ": " + lsPage;
            }

            fAsk("panel", UWModernPanel.Instance, "mOWorn", lOAt => UWModernPanel.Instance.TryGetEquipSlotAt(lOAt, out UWArmorItemMap.BodySlot leSlot) ? leSlot.ToString() : "nothing");
            fAsk("original page", UWModernInventoryPage.Instance, "mOWorn",
                lOAt => UWModernInventoryPage.Instance.TryGetEquipSlotAt(lOAt, out UWArmorItemMap.BodySlot leSlot) ? leSlot.ToString() : "nothing");

            if (CoopGame.IsUw2)
            {
                UWGameScreenUw2 lOScreen = UWGameScreenUw2.Current;

                fAsk("second game's page", lOScreen, "mOWorn", lOAt =>
                {
                    if (!lOScreen.TryGetOriginalPoint(lOAt, out float lfColumn, out float lfRow))
                        return "nothing";

                    object lOHit = typeof(UWGameScreenUw2).GetMethod("fInventoryHit", BindingFlags.Static | BindingFlags.NonPublic)
                        ?.Invoke(null, new object[] { Mathf.FloorToInt(lfColumn), (int)UWUiFit.FrameHeight - 1 - Mathf.FloorToInt(lfRow) });

                    return lOHit is int liHit && liHit > 0 ? UWInventoryModel.FromSavegameSlot(UWClassicLayoutUw2.Inventory.DisplayToSlot[liHit]).ToString() : "nothing";
                });
            }
            else if (UWScene.GameUi != null)
            {
                fAsk("first game's frame", UWScene.GameUi.Classic, "mWornImages",
                    lOAt => UWScene.GameUi.Classic.Inventory.GetArmorHitZoneUnderMouse(lOAt)?.ToString() ?? "nothing");
            }

            return lsTaken.Length > 0 ? lsTaken : "no page shows them";
        }

        private static void fPutOn(UWLevelLoader pOLoader, UWInventoryModel pOInventory, int piId, UWArmorItemMap.BodySlot peSlot)
        {
            UWObject lOThing = UWObjectFactory.Create(piId, pOLoader.UWDataImporter);

            if (lOThing == null)
                return;

            lOThing.WasSpawned = true;
            lOThing.SlotIndex = pOLoader.CurrentLevel.TakeStaticSlot();
            lOThing.Link = 0;

            bool lbOn = pOInventory.TryEquip(lOThing, peSlot, out UWObject _);

            Debug.Log("[Coop] scenario: dwarf: puts on 0x" + piId.ToString("X2") + " " + peSlot + ": " + lbOn);
        }

        // A Trilkhai was asked for a class or a skill.
        private static bool mbClassAsked;

        // -coop-trilkhai at the portrait question: no class and no skill was asked, and the sheet is the race's first level.
        private static void fSheetCheck(UWCharacterGeneration pOGeneration)
        {
            int liUnarmed = UWPlayerVitals.FirstNamedSkillNumber + (int)UWPlayerData.Skill.Unarmed;
            bool lbOk = !mbClassAsked && pOGeneration.ClassName == CoopRaces.Name(CoopRaces.Trilkhai)
                && pOGeneration.Strength == CoopTrilkhai.At(CoopTrilkhai.PinnacleStrength, 1)
                && pOGeneration.Dexterity == CoopTrilkhai.At(CoopTrilkhai.PinnacleDexterity, 1)
                && pOGeneration.Intelligence == CoopTrilkhai.At(CoopTrilkhai.PinnacleIntelligence, 1)
                && pOGeneration.GetSkill(UWPlayerVitals.AttackSkillNumber) == CoopTrilkhai.At(CoopTrilkhai.PinnacleAttack, 1)
                && pOGeneration.GetSkill(UWPlayerVitals.DefenceSkillNumber) == CoopTrilkhai.At(CoopTrilkhai.PinnacleDefense, 1)
                && pOGeneration.GetSkill(liUnarmed) == CoopTrilkhai.At(CoopTrilkhai.PinnacleUnarmed, 1);

            Debug.Log("[Coop] scenario: races: trilkhai sheet " + (lbOk ? "ok" : "FAILED") + ": class or skill asked " + mbClassAsked + ", shown as "
                + pOGeneration.ClassName + "; " + pOGeneration.Strength + "/" + pOGeneration.Dexterity + "/" + pOGeneration.Intelligence + ", attack "
                + pOGeneration.GetSkill(UWPlayerVitals.AttackSkillNumber) + ", defence " + pOGeneration.GetSkill(UWPlayerVitals.DefenceSkillNumber)
                + ", unarmed " + pOGeneration.GetSkill(liUnarmed) + ", vitality " + pOGeneration.MaxVitality + ", mana " + pOGeneration.MaxMana);
        }

        // -coop-trilkhai in the game: experience until the level stops rising; the numbers must be the race's at that level.
        private void fGrowthCheck(bool pbRaceOk)
        {
            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (lOVitals == null || mOSession.Loader == null)
            {
                Debug.Log("[Coop] scenario: races: trilkhai growth FAILED: no character");

                return;
            }

            string lsBefore = "level " + lOVitals.Level + ", " + CoopTrilkhai.Describe(lOVitals) + ", vitality " + lOVitals.MaxHP;
            int liStill = 0;

            for (int liGuard = 0; liGuard < 400 && liStill < 40; liGuard++)
            {
                int liLevel = lOVitals.Level;

                lOVitals.ChangeExperience(1000, mOSession.Loader.CurrentLevelIndex + 1);
                liStill = lOVitals.Level == liLevel ? liStill + 1 : 0;
            }

            int liUnarmed = UWPlayerVitals.FirstNamedSkillNumber + (int)UWPlayerData.Skill.Unarmed;
            bool lbOk = pbRaceOk && lOVitals.Level > 1
                && lOVitals.Strength == CoopTrilkhai.At(CoopTrilkhai.PinnacleStrength, lOVitals.Level)
                && lOVitals.Dexterity == CoopTrilkhai.At(CoopTrilkhai.PinnacleDexterity, lOVitals.Level)
                && lOVitals.Intelligence == CoopTrilkhai.At(CoopTrilkhai.PinnacleIntelligence, lOVitals.Level)
                && lOVitals.GetSkillByNumber(UWPlayerVitals.AttackSkillNumber) == CoopTrilkhai.At(CoopTrilkhai.PinnacleAttack, lOVitals.Level)
                && lOVitals.GetSkillByNumber(liUnarmed) == CoopTrilkhai.At(CoopTrilkhai.PinnacleUnarmed, lOVitals.Level);

            Debug.Log("[Coop] scenario: races: trilkhai growth " + (lbOk ? "ok" : "FAILED") + ": from " + lsBefore + " to level " + lOVitals.Level + ", "
                + CoopTrilkhai.Describe(lOVitals) + ", vitality " + lOVitals.MaxHP);
        }

        // -coop-dwarf at the portrait question: the class's base values with the race's change under the dealt values,
        // and the bonus points all dealt on top (the change sums to 0, so a human of the class has the same sum).
        private static void fRaceCheck(UWCharacterGeneration pOGeneration)
        {
            if (pOGeneration.Race == CoopRaces.Trilkhai)
            {
                fSheetCheck(pOGeneration);

                return;
            }

            UWMiscDataFiles.CharacterSkills lOSkills = typeof(UWCharacterGeneration).GetField("mOSkillData", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(pOGeneration) as UWMiscDataFiles.CharacterSkills;

            if (lOSkills == null || !lOSkills.TryGetBaseAttributes(pOGeneration.CharacterClass, out int liStrength, out int liDexterity, out int liIntelligence, out int liBonus))
            {
                Debug.Log("[Coop] scenario: dwarf: race check FAILED: no base values for class " + pOGeneration.CharacterClass);

                return;
            }

            int[] liChange = CoopRaces.Change[pOGeneration.Race];
            int liS = Mathf.Clamp(liStrength + liChange[0], 1, 30);
            int liD = Mathf.Clamp(liDexterity + liChange[1], 1, 30);
            int liI = Mathf.Clamp(liIntelligence + liChange[2], 1, 30);
            bool lbCapped = pOGeneration.Strength == 30 || pOGeneration.Dexterity == 30 || pOGeneration.Intelligence == 30;
            int liVitality = CoopRaces.Vitality[pOGeneration.Race];
            bool lbOk = pOGeneration.Race != CoopLook.RaceHuman && pOGeneration.Strength >= liS && pOGeneration.Dexterity >= liD && pOGeneration.Intelligence >= liI
                && (lbCapped || pOGeneration.Strength + pOGeneration.Dexterity + pOGeneration.Intelligence == liS + liD + liI + liBonus);

            Debug.Log("[Coop] scenario: dwarf: race check " + (lbOk ? "ok" : "FAILED") + ": race " + pOGeneration.Race + ", " + pOGeneration.ClassName
                + " base " + liStrength + "/" + liDexterity + "/" + liIntelligence + " + " + liBonus + " points; " + CoopRaces.Name((byte)pOGeneration.Race) + " base " + liS + "/" + liD + "/" + liI
                + "; dealt " + pOGeneration.Strength + "/" + pOGeneration.Dexterity + "/" + pOGeneration.Intelligence + ", vitality " + pOGeneration.MaxVitality
                + " (the race adds " + liVitality + " on " + UWExperience.GetMaximumHealth(pOGeneration.Strength, 1) + ")");
        }

        // The creation's Looks - and the mountain folk's Body first, their two figures and nothing else: a figure, a size and
        // a colour (shots creationbodies, creationlooks, creationsliders).
        private void fCreationLooks(int piRace)
        {
            if (piRace == CoopLook.RaceMountainFolk)
            {
                CoopCreationPortrait.OpenBodies();

                CoopPortraitGrid lOBodies = CoopCreationPortrait.BodyGrid;
                List<string> lsBodies = lOBodies.Describe();

                lOBodies.LightFace(lsBodies.Count - 1);
                fNamedShot("creationbodies", true);
                lOBodies.ChooseLit();
                Debug.Log("[Coop] scenario: creation looks: the mountain folk's bodies "
                    + (lsBodies.Count == 2 && lsBodies.TrueForAll(s => s.StartsWith("body dwarf")) ? "ok" : "FAILED") + ": " + string.Join(", ", lsBodies));
            }

            CoopCreationPortrait.OpenLooks();

            CoopLookScreen lOScreen = CoopCreationPortrait.Looks;

            if (!lOScreen.IsOpen)
            {
                Debug.Log("[Coop] scenario: creation looks: DID NOT OPEN");

                return;
            }

            List<string> lsMain = lOScreen.Answers();
            bool lbFigure = piRace != CoopLook.RaceMountainFolk && piRace != CoopLook.RaceTrilkhai;
            bool lbOk = !lsMain.Contains("Body") && !lsMain.Contains("Portrait") && lsMain.Contains("Colors") && lsMain.Contains("Figure") == lbFigure;

            lOScreen.Tick(false);
            fNamedShot("creationlooks", true);

            if (lOScreen.Press("Figure"))
            {
                List<string> lsFigures = lOScreen.Answers();

                lOScreen.Press(lsFigures.Count > 3 ? lsFigures[2] : lsFigures[0]);
                lOScreen.Press("Done");
            }

            lbOk &= lOScreen.Press("Size") && lOScreen.Press("Tall") && lOScreen.Press("Colors");
            lbOk &= lOScreen.Press(lOScreen.Answers()[0]) && lOScreen.Slide("Hue", 220) && lOScreen.Slide("Saturation", 6);
            lOScreen.Tick(false);
            fNamedShot("creationsliders", true);
            lbOk &= lOScreen.Press("Done") && lOScreen.Press("Done") && lOScreen.Press("Done") && !lOScreen.IsOpen;
            Debug.Log("[Coop] scenario: creation looks " + (lbOk ? "ok" : "FAILED") + ": the first page offers " + string.Join(", ", lsMain));
        }

        private void fCreationPortrait()
        {
            CoopCreationPortrait.Open();

            CoopPortraitGrid lOGrid = CoopCreationPortrait.Grid;

            if (!lOGrid.IsOpen)
            {
                Debug.Log("[Coop] scenario: portraits: the creation's grid DID NOT OPEN");

                return;
            }

            List<string> lsFaces = lOGrid.Describe();

            lOGrid.LightFace(Mathf.Max(0, lsFaces.FindIndex(psFace => psFace.StartsWith("named"))));
            lOGrid.ChooseLit();
            msCreationPortrait = CoopPortraits.SetName(CoopCreationPortrait.ChosenSet) + " " + CoopCreationPortrait.ChosenIndex;

            // The body grid (the second woman's body, whatever the sex): its shot open, the left page's after.
            CoopCreationPortrait.OpenBodies();

            CoopPortraitGrid lOBodies = CoopCreationPortrait.BodyGrid;
            List<string> lsBodies = lOBodies.Describe();

            lOBodies.LightFace(Mathf.Max(0, lsBodies.IndexOf("body woman 2")));
            fNamedShot("creationbodies", true);
            lOBodies.ChooseLit();
            msCreationPortrait += ", body " + CoopBodies.Name(CoopCreationPortrait.ChosenBody) + " of " + lsBodies.Count + " bodies";
            fCreationLooks(CoopLook.RaceHuman);
            fNamedShot("creation", true);
            Debug.Log("[Coop] scenario: portraits: at the creation chose " + msCreationPortrait + " of " + lsFaces.Count + " faces");
        }

        private void fPortraitScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Portraits || mOSession.IsHost || miPortraitStep >= 99 || Time.unscaledTime < mfNextPortraitStep)
                return;

            if (miPortraitStep < 0)
            {
                if (Time.unscaledTime - mOSession.InGameSince < 8f || !mOSession.HelloOk || !mOSession.Join.InWorld || !mOSession.CanOpenLookScreen)
                    return;

                mOSession.OpenLookScreen(pOLoader);
                miPortraitStep = 0;
                mfNextPortraitStep = Time.unscaledTime + 1.5f;
                Debug.Log("[Coop] scenario: portraits: the conversation's face now " + UWConversationLayout.ChosenPortraitType + " "
                    + UWConversationLayout.ChosenPortraitIndex + ", appearance screen " + (mOSession.LookScreen.IsOpen ? "open" : "DID NOT OPEN"));

                return;
            }

            mfNextPortraitStep = Time.unscaledTime + 1.5f;

            CoopLookScreen lOScreen = mOSession.LookScreen;
            CoopPortraitGrid lOGrid = lOScreen.Portraits;

            if (!lOScreen.IsOpen && miPortraitStep < 6)
            {
                Debug.Log("[Coop] scenario: portraits: appearance screen closed before step " + miPortraitStep);
                miPortraitStep = 99;

                return;
            }

            switch (miPortraitStep++)
            {
                case 0:
                    lOScreen.Press("Portrait");
                    fNamedShot("portraits1");
                    break;
                case 1:
                    lOGrid.ScrollTo(99);
                    fNamedShot("portraits2");
                    break;
                case 2:
                    lOGrid.LightFace(lOGrid.FaceCount - 1);
                    lOGrid.ChooseLit();
                    break;
                case 3:
                    lOScreen.Press("Body");
                    fNamedShot("bodies");
                    break;
                case 4:
                    lOScreen.Bodies.LightFace(lOScreen.Bodies.FaceCount - 1);
                    lOScreen.Bodies.ChooseLit();
                    break;
                case 5:
                    lOScreen.Press("Done");
                    break;
                case 6:
                    fNamedShot("paperdoll");
                    break;
                default:
                    miPortraitStep = 99;
                    Debug.Log("[Coop] scenario: portraits: creation " + msCreationPortrait + "; back a page " + (msWentBack ?? "not tried") + "; in the game " + lOGrid.FaceCount + " faces in "
                        + lOGrid.Rows + " rows, scrolled to row " + lOGrid.TopRow + ", kept " + mOSession.LocalLook.Describe()
                        + "; the conversation's face " + UWConversationLayout.ChosenPortraitType + " " + UWConversationLayout.ChosenPortraitIndex
                        + "; the paperdoll shows the figure " + CoopBodies.ShowsFigure);
                    break;
            }
        }

        private void fMusicScenario()
        {
            if (!mOOptions.Music || !mOSession.IsHost || miMusicStep >= 4)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                if (miMusicStep == 0)
                    mfMusicSince = -1f;

                return;
            }

            if (mfMusicSince < 0f)
                mfMusicSince = Time.unscaledTime;

            UWDataImport.UWData.IUWMusicDirector lIMusic = UWAudioService.Music;
            float lfNow = Time.unscaledTime;

            if (lIMusic == null || (miMusicStep == 0 ? lfNow - mfMusicSince < 6f : lfNow - mfMusicAt < 2f))
                return;

            miMusicThemes[miMusicStep] = lIMusic.CurrentTheme;
            mfMusicAt = lfNow;

            switch (miMusicStep)
            {
                case 0:
                    mbMusicBefore = UWCombatMusic.Enabled;
                    UWCombatMusic.Enabled = false;
                    lIMusic.WeaponDrawn(true);
                    lIMusic.PlayerDamaged(10, 10, false);
                    lIMusic.MarkCombat();
                    break;

                case 1:
                    UWCombatMusic.Enabled = true;
                    lIMusic.PlayerDamaged(10, 10, false);
                    lIMusic.MarkCombat();
                    break;

                case 2:
                    UWCombatMusic.Enabled = false;
                    break;

                default:
                    lIMusic.WeaponDrawn(false);
                    UWCombatMusic.Enabled = mbMusicBefore;
                    Debug.Log("[Coop] scenario: music: music on " + UWSoundOptions.MusicEnabled + ", theme " + miMusicThemes[0] + "; a fight with combat music off -> "
                        + miMusicThemes[1] + " (kept " + (miMusicThemes[1] == miMusicThemes[0]) + "); on -> " + miMusicThemes[2] + " (changed "
                        + (miMusicThemes[2] != miMusicThemes[1]) + "); off again -> " + miMusicThemes[3] + " (left the fight theme "
                        + (miMusicThemes[3] != miMusicThemes[2]) + ")");
                    break;
            }

            miMusicStep++;
        }

        // -coop-swingsync (both; the host with -coop-face): 10 s after both stand in one world the client begins a slash, a bash, a stab, a shot
        // and a cast, one every 2.5 s, through the game's own hook (UWCoopHooks.PlayerSwing, as the weapon's release, a launched missile
        // and a spell call it); the host takes a shot 0.25 s after each arrives and logs what its figure of the client is doing.
        private int miSwingStep;
        private int miSwingSeen;
        private float mfSwingSince = -1f;
        private float mfSwingAt;
        private float mfSwingShotAt = -1f;

        private void fSwingScenario()
        {
            if (!mOOptions.SwingSync || miSwingStep >= 5)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                mfSwingSince = -1f;

                return;
            }

            if (mfSwingSince < 0f)
                mfSwingSince = Time.unscaledTime;

            float lfNow = Time.unscaledTime;

            if (!mOSession.IsHost)
            {
                if (lfNow - mfSwingSince > 10f && lfNow - mfSwingAt > 2.5f)
                {
                    UWCoopHooks.PlayerSwing?.Invoke(miSwingStep);
                    Debug.Log("[Coop] scenario: swing: sent kind " + miSwingStep);
                    mfSwingAt = lfNow;
                    miSwingStep++;

                    if (miSwingStep == 5)
                        Debug.Log("[Coop] scenario: swing: sent 5");
                }

                return;
            }

            CoopAvatar lOAvatar = mOSession.Avatar;

            if (lOAvatar == null)
                return;

            if (lOAvatar.SwingsSeen > miSwingSeen && mfSwingShotAt < 0f)
            {
                miSwingSeen = lOAvatar.SwingsSeen;
                mfSwingShotAt = lfNow + 0.25f;
            }

            if (mfSwingShotAt >= 0f && lfNow >= mfSwingShotAt)
            {
                mfSwingShotAt = -1f;
                Debug.Log("[Coop] scenario: swing: " + miSwingSeen + " seen, the figure is " + lOAvatar.Describe());
                fNamedShot("swing" + miSwingSeen);

                if (miSwingSeen >= 5)
                {
                    miSwingStep = 5;
                    Debug.Log("[Coop] scenario: swing: done, " + lOAvatar.SwingsSeen + " swings seen");
                }
            }
        }

        // -coop-voicetest (both; the client with -coop-tele 2,0): a 440 Hz tone is each player's voice (the real Opus coding, connection, decoder and
        // stream); 12 s after both stand in one world, and again 8 s later, each logs what it has heard: frames, the loudest sample, the
        // gain the distance and the walls gave, and the gain curve's own values.
        private int miVoiceStep;
        private float mfVoiceSince = -1f;

        private void fVoiceScenario()
        {
            if (!mOOptions.VoiceTest || miVoiceStep >= 2 || mOSession.Voice == null)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                mfVoiceSince = -1f;

                return;
            }

            if (mfVoiceSince < 0f)
                mfVoiceSince = Time.unscaledTime;

            if (Time.unscaledTime - mfVoiceSince < 12f + (miVoiceStep * 8f))
                return;

            CoopVoice lOVoice = mOSession.Voice;

            Debug.Log("[Coop] scenario: voice: " + (miVoiceStep + 1) + ": ready " + lOVoice.Ready + ", sent " + lOVoice.Sent + ", received " + lOVoice.Received + ", loudest "
                + lOVoice.LoudestHeard.ToString("F2") + ", other speaking " + lOVoice.OtherSpeaking + "; the other is " + lOVoice.LastDistance.ToString("F1") + " tiles away through "
                + lOVoice.LastWalls + " walls, gain " + lOVoice.LastGain.ToString("F2") + "; the curve: 2 tiles " + CoopVoice.GainAt(2f, 2f, 20f).ToString("F2") + ", 8 tiles "
                + CoopVoice.GainAt(8f, 2f, 20f).ToString("F2") + ", 14 tiles " + CoopVoice.GainAt(14f, 2f, 20f).ToString("F2") + ", 20 tiles " + CoopVoice.GainAt(20f, 2f, 20f).ToString("F2"));

            Debug.Log("[Coop] scenario: voice: " + (miVoiceStep + 1) + ": the stream " + (lOVoice.StreamPlaying ? "plays" : "does not play") + ", " + lOVoice.Played + " samples to the output");

            // The wall count on the level's own tiles: from here to a point 12 tiles off in each of the four directions.
            Camera lOCamera = Camera.main;

            if (lOCamera != null && mOSession.Loader != null)
            {
                Vector3 lOHere = lOCamera.transform.position;
                float lfStep = 12f * UWWorldScale.TileSize;
                string lsWalls = string.Empty;

                foreach (Vector3 lODirection in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                    lsWalls += " " + CoopVoice.WallsBetween(mOSession.Loader, lOHere, lOHere + (lODirection * lfStep));

                Debug.Log("[Coop] scenario: voice: " + (miVoiceStep + 1) + ": solid tiles on a 12-tile line east, west, north, south:" + lsWalls);
            }

            if (miVoiceStep == 1)
                Debug.Log("[Coop] scenario: voice: done, received " + lOVoice.Received + " frames, loudest " + lOVoice.LoudestHeard.ToString("F2"));

            miVoiceStep++;
        }

        // -coop-ps1-music (the host): once the disc's pieces are written into the PSX Content Injector's mod, the music director is asked for the
        // level themes (2, 3 and 4), the armed and fanfare themes and the three combat themes, one every 4 s; CoopModMusic logs every piece it hands the mixer,
        // the mixer's state is logged after each, and the last line counts the picks of the disc's music.
        private int miPs1MusicStep;
        private int miPs1PicksBefore;
        private float mfPs1MusicAt = -100f;
        private static readonly int[] Ps1MusicThemes = { 2, 2, 2, 3, 4, 3, 4, 8, 9, 5, 6, 7 };

        private void fPs1MusicScenario()
        {
            // After the themes (the first game): /music pc must leave the mod's pieces out, /music psx bring them back.
            if (!CoopPsx.MusicWanted || !mOSession.IsHost || miPs1MusicStep > Ps1MusicThemes.Length + (CoopGame.IsUw2 ? 0 : 3) || !mOSession.Join.InWorld || CoopPsx.MusicRunning
                || !CoopPsxInjector.HasMusic(CoopPsx.ModFolder) || !CoopPsx.InForce)
                return;

            UWDataImport.UWData.IUWMusicDirector lIMusic = UWAudioService.Music;
            UWAudioMixer lOMixer = UWAudioMixer.Instance;
            float lfNow = Time.unscaledTime;

            if (lIMusic == null || lOMixer == null || lfNow - mfPs1MusicAt < 4f)
                return;

            if (miPs1MusicStep > Ps1MusicThemes.Length)
            {
                int liCommand = miPs1MusicStep - Ps1MusicThemes.Length;

                if (liCommand == 1)
                {
                    miPs1PicksBefore = CoopModMusic.Picks;
                    Debug.Log("[Coop] scenario: ps1 music: /music pc -> " + CoopPsx.Command("pc"));
                }
                else if (liCommand == 2)
                {
                    Debug.Log("[Coop] scenario: ps1 music: with /music pc the picks went " + miPs1PicksBefore + " -> " + CoopModMusic.Picks + " (left out " + (CoopModMusic.Picks == miPs1PicksBefore) + ")");
                    miPs1PicksBefore = CoopModMusic.Picks;
                    Debug.Log("[Coop] scenario: ps1 music: /music psx -> " + CoopPsx.Command("psx"));
                }
                else
                {
                    Debug.Log("[Coop] scenario: ps1 music: with /music psx the picks went " + miPs1PicksBefore + " -> " + CoopModMusic.Picks + " (back " + (CoopModMusic.Picks > miPs1PicksBefore) + ")");
                }

                mfPs1MusicAt = lfNow;
                miPs1MusicStep++;

                return;
            }

            if (miPs1MusicStep > 0)
                Debug.Log("[Coop] scenario: ps1 music: asked theme " + Ps1MusicThemes[miPs1MusicStep - 1] + ", now theme " + lIMusic.CurrentTheme + ", mixer ready " + lOMixer.IsReady
                    + ", music playing " + lOMixer.IsMusicPlaying);

            if (miPs1MusicStep < Ps1MusicThemes.Length)
                lIMusic.Request(Ps1MusicThemes[miPs1MusicStep]);
            else
                Debug.Log("[Coop] scenario: ps1 music: done, " + System.IO.Directory.GetFiles(CoopPsxInjector.MusicFolderOf(CoopPsx.ModFolder), "*.wav").Length + " pieces, picks "
                    + (CoopGame.IsUw2 ? "none (the second game keeps its own music)" : CoopModMusic.Picks.ToString()));

            mfPs1MusicAt = lfNow;
            miPs1MusicStep++;
        }

        // -coop-healother (both; the client with -coop-tele 1,0, the host with -coop-face): 6 s after both stand in one world
        // the client takes a hit of half its hit points; once the host has faced the client for 2 s it casts the first game's
        // Lesser Heal through the game's own spell effect (UWSpellCasting.ApplyEffect, as the runes' cast does after its
        // checks), which must go to the client. Each logs what it gave or took 4 s later.
        private int miHealStep;
        private float mfHealSince = -1f;
        private float mfHealAt;

        private void fHealScenario()
        {
            if (!mOOptions.HealOther || miHealStep >= 3)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld)
            {
                if (miHealStep == 0)
                    mfHealSince = -1f;

                return;
            }

            if (mfHealSince < 0f)
                mfHealSince = Time.unscaledTime;

            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (lOVitals == null)
                return;

            if (miHealStep == 0)
            {
                if (!mOSession.IsHost && Time.unscaledTime - mfHealSince > 6f)
                {
                    int liBefore = lOVitals.CurrentHP;

                    UWDamagePipeline.Apply(lOVitals, UWDamageRequest.Plain(Mathf.Max(1, liBefore / 2), 0));
                    Debug.Log("[Coop] scenario: healother: hurt from " + liBefore + " to " + lOVitals.CurrentHP + " of " + lOVitals.MaxHP);
                    miHealStep = 1;
                    mfHealAt = Time.unscaledTime;
                }
                else if (mOSession.IsHost && mbFaced && Time.unscaledTime - mfFacedAt > 2f && Time.unscaledTime - mfHealSince > 10f)
                {
                    bool lbInFront = CoopHealOther.InFront(mOSession);
                    int liMine = lOVitals.CurrentHP;
                    string lsCast = fCastHeal(mOSession.Loader);

                    Debug.Log("[Coop] scenario: healother: the client in front " + lbInFront + ", cast: " + lsCast + ", given " + mOSession.HealOther.Given
                        + ", the host's own hit points " + liMine + " -> " + lOVitals.CurrentHP);
                    miHealStep = 1;
                    mfHealAt = Time.unscaledTime;
                }

                return;
            }

            if (miHealStep == 1 && Time.unscaledTime - mfHealAt > 4f)
            {
                miHealStep = mOSession.IsHost || mOSession.HealOther.Taken > 0 || Time.unscaledTime - mfHealAt > 20f ? 3 : 1;

                if (miHealStep < 3)
                    return;

                if (mOSession.IsHost)
                    Debug.Log("[Coop] scenario: healother: given " + mOSession.HealOther.Given);
                else
                    Debug.Log("[Coop] scenario: healother: taken " + mOSession.HealOther.Taken + ", the last " + mOSession.HealOther.LastTaken);
            }
        }

        // The first heal spell of the running game's list that is not the full heal, through the game's own effect with this
        // player's spell host.
        private static string fCastHeal(UWLevelLoader pOLoader)
        {
            UWRunicMagic.Spell? lOHeal = null;

            foreach (UWRunicMagic.Spell lOSpell in UWRunicMagic.AllSpells)
            {
                if (lOSpell.MajorClass == 4 && UWRunicMagic.GetEffectMinor(lOSpell.MinorClass) != 0xF)
                {
                    lOHeal = lOSpell;

                    break;
                }
            }

            if (lOHeal == null || pOLoader == null)
                return "no heal spell";

            IUWSpellHost lIHost;

            if (CoopGame.IsUw2)
            {
                UWWorld lOWorld = UWWorld.Of(pOLoader);

                if (lOWorld == null || UWVitalsUw2.Current == null)
                    return "no world";

                lIHost = new UWSpellHostUw2(UWVitalsUw2.Current, pOLoader, UWSleepUw2.ScrollOf(lOWorld));
            }
            else
            {
                UWGameUI lOUi = UWScene.GameUi;

                if (lOUi == null || lOUi.mCharacter == null)
                    return "no game screen";

                lIHost = new UWSpellHost(lOUi.mCharacter, lOUi.mOInteraction != null ? lOUi.mOInteraction : lOUi.GetComponent<Interaction>(), pOLoader, lOUi.mOUWData, lOUi);
            }

            return "spell " + lOHeal.Value.Index + " (class 4, minor " + lOHeal.Value.MinorClass + ") took " + UWSpellCasting.ApplyEffect(lOHeal.Value, false, lIHost);
        }

        // -coop-wipe (with -coop-coopsave on both): once both have saved into one slot together, the client's hit points go
        // to 0 3 s later (it goes down), the host's 6 s later (both down); the host answers its question Go back 3 s after
        // it opens. After the load each logs its hit points once it has been in the dungeon 8 s, the client also once it
        // stands in the host's world again.
        private int miWipeStep;
        private float mfWipeAt;
        private float mfWipeQuestionAt = -1f;

        private void fWipeScenario()
        {
            if (!mOOptions.Wipe || miWipeStep >= 5)
                return;

            UWPlayerVitals lOVitals = CoopGame.Vitals;
            float lfNow = Time.unscaledTime;

            switch (miWipeStep)
            {
                case 0:
                    if (mOSession.Save.SharedSlot > 0 && lOVitals != null)
                    {
                        miWipeStep = 1;
                        mfWipeAt = lfNow;
                        Debug.Log("[Coop] scenario: wipe: both saved into slot " + mOSession.Save.SharedSlot + ", hit points " + lOVitals.CurrentHP);
                    }

                    break;

                case 1:
                    if (lfNow - mfWipeAt > (mOSession.IsHost ? 6f : 3f) && lOVitals != null)
                    {
                        miWipeStep = 2;
                        Debug.Log("[Coop] scenario: wipe: this player's hit points go to 0 (were " + lOVitals.CurrentHP + ")");
                        lOVitals.ApplyConversationValues(lOVitals.Hunger, 0, lOVitals.CurrentMana, lOVitals.Poison);
                    }

                    break;

                case 2:
                    if (mOSession.IsHost && mOSession.Wipe.QuestionOpen)
                    {
                        if (mfWipeQuestionAt < 0f)
                            mfWipeQuestionAt = lfNow;
                        else if ((lfNow - mfWipeQuestionAt > 2.5f && (mbShotDone || string.IsNullOrEmpty(mOOptions.ShotPath))) || lfNow - mfWipeQuestionAt > 20f)
                        {
                            miWipeStep = 3;
                            Debug.Log("[Coop] scenario: wipe: answered go back " + mOSession.Wipe.Choose(mOSession, true));
                        }
                    }
                    else if (mOSession.Wipe.Loads > 0)
                    {
                        miWipeStep = 3;
                    }

                    break;

                case 3:
                    // In the game loaded, not the one still standing the frame the load was asked for: 10 s after it (the first
                    // game loads within a frame, so the time in the dungeon does not start again), 2 s in the dungeon at least.
                    if (mOSession.Wipe.Loads > 0 && mOSession.InGame && lfNow - mOSession.Wipe.LastLoadAt > 10f && lfNow - mOSession.InGameSince > 2f
                        && lOVitals != null)
                    {
                        miWipeStep = mOSession.IsHost ? 5 : 4;
                        Debug.Log("[Coop] scenario: wipe: after going back: " + mOSession.Wipe.LastLoad + ", hit points " + lOVitals.CurrentHP + " of " + lOVitals.MaxHP
                            + ", down " + (mOSession.Down.IsDown ? "yes" : "no"));
                    }

                    break;

                case 4:
                    if (mOSession.PartnerInWorld && mOSession.Join.InWorld)
                    {
                        miWipeStep = 5;
                        Debug.Log("[Coop] scenario: wipe: in " + mOSession.PeerName + "'s world again, " + mOSession.PeerName + " up: " + (!mOSession.Remote.Downed && mOSession.Remote.HitPoints > 0 ? "yes" : "no"));
                    }

                    break;
            }
        }

        private static bool fOpenMap(UWLevelLoader pOLoader)
        {
            if (!CoopGame.IsUw2)
                return UWScene.GameUi != null && UWScene.GameUi.Map != null && UWScene.GameUi.Map.ShowMap(pOLoader.CurrentLevelIndex);

            UWGameScreenUw2 lOScreen = UWGameScreenUw2.Current;

            if (lOScreen == null)
                return false;

            if (lOScreen.ModernCarriesMap && lOScreen.ModernOpenMap())
                return true;

            // No map carried: the game screen's own private step that the carried map's use takes (the screen must know
            // its map is open: its pointer and keys go to it).
            MethodInfo lOOpen = typeof(UWGameScreenUw2).GetMethod("fOpenMap", BindingFlags.Instance | BindingFlags.NonPublic);

            if (lOOpen != null)
                lOOpen.Invoke(lOScreen, null);

            return UWMapScreenUw2.IsOpen;
        }

        private static void fMakeACreature(UWLevelLoader pOLoader)
        {
            // A copy of the list: a placed creature joins it.
            foreach (UWCritter lOCritter in new List<UWCritter>(UWCritter.Active))
            {
                if (lOCritter == null || lOCritter.Index <= 1 || lOCritter.Record == null || lOCritter.Record.HitPoints <= 0)
                    continue;

                UWNpc lOTemplate = lOCritter.Record.Npc;
                UWNpc lOCopy = UWObjectFactory.Create(lOTemplate.ID, pOLoader.UWDataImporter) as UWNpc;

                if (lOCopy == null)
                    continue;

                byte[] lyRecord = CoopCreatures.Snapshot(lOCritter);

                UWObjectRecordCodec.Read(lyRecord, 3, lOCopy);
                lOCopy.Link = 0;
                UWNpcRecordCodec.Read(lyRecord, 3 + UWObjectRecordCodec.RecordSize, lOCopy);
                lOCopy.WasSpawned = true;

                bool lbPlaced = pOLoader.PutAtTemplatePosition(lOCopy, lOTemplate.TileX, lOTemplate.TileY, 8);
                int liIndex = pOLoader.CurrentLevel.Masterlist.IndexOf(lOCopy);

                Debug.Log("[Coop] scenario: spawn: the host made creature " + liIndex + " (object 0x" + lOCopy.ID.ToString("X") + ", a copy of " + lOCritter.Index
                    + ") placed " + lbPlaced + ", picture " + (liIndex > 1 && UWCritter.AtIndex(liIndex) != null));

                // No room by this one (the game found no spot that fits, or culled it): the next creature's copy.
                if (lbPlaced)
                    return;
            }

            Debug.Log("[Coop] scenario: spawn: no living creature to copy");
        }

        // Half the health, and every dream seen (the first game's quest flag 37 with the story dreams due cleared, the second
        // game's dream bits), so the night is a black moment and not a cutscene.
        private static void fTiredAndHurt()
        {
            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (lOVitals != null)
                lOVitals.ApplyConversationValues(lOVitals.Hunger, Mathf.Max(1, lOVitals.MaxHP / 2), lOVitals.CurrentMana, 0);

            if (CoopGame.IsUw2)
            {
                UWPlayerFile lOFile = UWPlayerStore.CurrentFileUw2;

                if (lOFile != null)
                    lOFile.Record[UWStoryRulesUw2.DreamFlagsOffset] = 0x7F;
            }
            else
            {
                UWQuestFlags.Set(UWPlayerData.DreamQuestFlag, 0x3F3);
            }

            Debug.Log("[Coop] scenario: rest: health " + (lOVitals != null ? lOVitals.CurrentHP + "/" + lOVitals.MaxHP + ", hunger " + lOVitals.Hunger + ", clock " + lOVitals.ClockValue : "?"));
        }

        // -coop-down: 12 s in, this player's hit points drop to zero the way a conversation can set them (the game's Died
        // event, the same path as a killing blow).
        private bool mbDownDone;
        private float mfRemoteDownSeen = -1f;

        private void fDownSelf()
        {
            if (!mOOptions.DownSelf || mbDownDone || !mOSession.HelloOk || !mOSession.PartnerInWorld || !mOSession.Join.InWorld || Time.unscaledTime - mOSession.InGameSince < 12f
                || (mOOptions.HasTele && !mbApproached) || (mOOptions.Level > 0 && !fOnTestLevel(mOSession.Loader)))
                return;

            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (lOVitals == null)
                return;

            mbDownDone = true;

            if (mOOptions.Jail)
                fNameACastleKiller(mOSession.Loader);

            Debug.Log("[Coop] scenario: this player's hit points go to 0 (were " + lOVitals.CurrentHP + ")");
            lOVitals.ApplyConversationValues(lOVitals.Hunger, 0, lOVitals.CurrentMana, lOVitals.Poison);
        }

        // -coop-jail: one of the castle's people on this level written down as the last to hit this player, as his blow would.
        private static void fNameACastleKiller(UWLevelLoader pOLoader)
        {
            UWPlayerFile lOFile = UWPlayerStore.CurrentFileUw2;
            UWLevel lOLevel = pOLoader.CurrentLevel;

            for (int liSlot = 2; lOFile != null && liSlot < 256 && liSlot < lOLevel.Masterlist.Count; liSlot++)
            {
                if (lOLevel.Masterlist[liSlot] is UWNpc lONpc && UWDeathRulesUw2.JailsKiller(pOLoader.CurrentLevelIndex + 1, lONpc)
                    && new UWCritterRecord(lONpc).HitPoints > 0)
                {
                    UWDeathRulesUw2.SetPlayerLastHit(lOFile, liSlot);
                    Debug.Log("[Coop] scenario: the last to hit this player was creature " + liSlot + " ('"
                        + UWText.ObjectName(pOLoader.UWDataImporter, lONpc.ID) + "', who " + lONpc.NPCwhoami + ")");

                    return;
                }
            }

            Debug.Log("[Coop] scenario: none of the castle's people on this level");
        }

        // Walks about with the game's own easy-movement steps (half a tile, a 45-degree turn): two steps forward, four
        // turns (a half turn), two steps, four turns back. Starts 12 s after the game started.
        private static readonly int[] PaceCommands =
        {
            UWEasyMovement.CommandStepForward, UWEasyMovement.CommandStepForward,
            UWEasyMovement.CommandTurnRight, UWEasyMovement.CommandTurnRight, UWEasyMovement.CommandTurnRight, UWEasyMovement.CommandTurnRight,
            UWEasyMovement.CommandStepForward, UWEasyMovement.CommandStepForward,
            UWEasyMovement.CommandTurnRight, UWEasyMovement.CommandTurnRight, UWEasyMovement.CommandTurnRight, UWEasyMovement.CommandTurnRight
        };

        private void fPace()
        {
            if (!mOOptions.Pace || !mOSession.HelloOk || !mOSession.HasRemote || Time.unscaledTime - mOSession.InGameSince < 12f
                || Time.unscaledTime < mfNextPace || UWScene.Player == null)
                return;

            UWPlayerMovement lOMovement = UWScene.Player.GetComponent<UWPlayerMovement>();

            if (lOMovement == null)
                return;

            // A step a wall refuses is given up after a few tries (the second game starts in a small cabin).
            if (lOMovement.TryEasyMovement(PaceCommands[miPaceStep % PaceCommands.Length]) || ++miPaceRefused >= 3)
            {
                miPaceStep++;
                miPaceRefused = 0;
            }

            mfNextPace = Time.unscaledTime + 0.4f;
        }

        // The rest of a burst: more shots after the first, with what the other player's figure is doing logged each time.
        private void fBurst()
        {
            if (!mbShotDone || miBurstTaken >= mOOptions.Burst || Time.unscaledTime < mfNextBurst)
                return;

            miBurstTaken++;
            mfNextBurst = Time.unscaledTime + 0.4f;

            string lsPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(mOOptions.ShotPath) ?? string.Empty,
                System.IO.Path.GetFileNameWithoutExtension(mOOptions.ShotPath) + "_" + miBurstTaken + System.IO.Path.GetExtension(mOOptions.ShotPath));

            if (mOSession.Avatar != null)
                Debug.Log("[Coop] avatar before burst shot " + miBurstTaken + ": " + mOSession.Avatar.Motion());

            CoopShot.Take(lsPath);
        }

        // ------------------------------------------------------------------ screenshot

        // The game's own picture; never the desktop.
        private void fShot(UWLevelLoader pOLoader)
        {
            if (string.IsNullOrEmpty(mOOptions.ShotPath) || mbShotDone || !mOSession.HelloOk || !mOSession.HasRemote)
                return;

            if (Time.unscaledTime - mOSession.RemoteSince < mOOptions.ShotDelay)
                return;

            // Kill scenario: the remains need a few seconds after the creature is gone (host: killed, client: puppet removed).
            bool lbAfterKill = !mOOptions.Kill
                || (mOSession.IsHost ? mbKilled && Time.unscaledTime - mfKilledAt > 5f : mfGoneAt >= 0f && Time.unscaledTime - mfGoneAt > 3f);

            // Fight: the client shoots after its blows, the host a little later.
            bool lbAfterFight = !mOOptions.Fight
                || (StaysPut ? Time.unscaledTime - mOSession.InGameSince > 40f : mbFaced && miHits >= 1 && Time.unscaledTime - mfNextHit > 4f);

            // Door scenario: the host has opened it (or this window's door has followed) and the leaf had time to swing.
            bool lbAfterDoor = mOSession.IsHost != mOOptions.DoorByClient
                ? mbDoorOpened && Time.unscaledTime - mfDoorOpenedAt > 6f
                : mfDoorSeenOpenAt >= 0f && Time.unscaledTime - mfDoorSeenOpenAt > 4f;

            // Item scenario: the client put the candle down (host: it arrived), and the feed had time to bring it back.
            bool lbAfterItems = mOSession.IsHost
                ? mfItemSeenAt >= 0f && Time.unscaledTime - mfItemSeenAt > 5f
                : mbPutDown && Time.unscaledTime - mfPutAt > 5f;

            // Down scenarios: 1.5 s after a player is down (the revival takes about 3 s of holding): that player's own
            // window, and the other one's, which sees the figure lying.
            if (mOSession.HasRemote && mOSession.Remote.Downed)
            {
                if (mfRemoteDownSeen < 0f)
                    mfRemoteDownSeen = Time.unscaledTime;
            }
            else
            {
                mfRemoteDownSeen = -1f;
            }

            bool lbDownShot = mOSession.Down.IsDown ? Time.unscaledTime - mOSession.Down.DownSince > 1.5f
                : mfRemoteDownSeen >= 0f && Time.unscaledTime - mfRemoteDownSeen > 1.5f;

            bool lbReady = mOOptions.Party
                ? miPartyStep >= 2 && Time.unscaledTime - mfPartyAt > 3f
                : mOOptions.Rest
                ? (mOSession.IsHost ? mfQuestionSeen >= 0f && Time.unscaledTime - mfQuestionSeen > 1f : miRestStep >= 4 && Time.unscaledTime - mfRestAt > 2f)
                : mOOptions.Wipe && mOSession.IsHost
                ? mOSession.Wipe.QuestionOpen && mfWipeQuestionAt >= 0f && Time.unscaledTime - mfWipeQuestionAt > 1.5f
                : mOOptions.HealOther
                ? miHealStep >= 3
                : mOOptions.CoopSave
                ? (mOSession.IsHost ? miCoopSaveStep >= 3 : mOSession.Save.QuestionOpen && mfCoopSaveQuestionAt >= 0f && Time.unscaledTime - mfCoopSaveQuestionAt > 1.5f)
                : mOOptions.Bring
                ? (mOSession.IsHost ? miBringStep >= 3 : mOSession.Bring.QuestionOpen && mfBringQuestionAt >= 0f && Time.unscaledTime - mfBringQuestionAt > 1.5f)
                : mOOptions.Goto
                ? miGotoStep >= 2 && Time.unscaledTime - mfGotoAt > 0.5f
                : mOOptions.Call
                ? miCallStep >= 4
                : mOOptions.Map
                ? miMapStep >= 2 && Time.unscaledTime - mfMapAt > 0.5f
                : mOOptions.Inspect
                ? InspectShotReady
                : mOOptions.Shield
                ? ShieldShotReady
                : mOOptions.Arrows
                ? ArrowsShotReady
                : mOOptions.Drops
                ? DropsShotReady
                : mOOptions.Ambient
                ? AmbientShotReady
                : mOOptions.Throw
                ? mOSession.Flights.InTheAir > 0
                : mOOptions.Notes
                ? miNoteStep == 3
                : mOOptions.DownSelf || mOOptions.AutoRevive
                ? lbDownShot
                : mOOptions.Levels
                ? Time.unscaledTime - mOSession.InGameSince > 70f
                : mOOptions.Items
                ? (mbApproached && mbFaced && Time.unscaledTime - mfFacedAt > 0.3f && lbAfterItems) || mbNoItem
                : mOOptions.Door
                ? (mbApproached && mbFaced && Time.unscaledTime - mfFacedAt > 0.3f && lbAfterDoor) || mbNoDoor
                : mOOptions.Creature
                ? ((mbApproached || (mOOptions.Fight && StaysPut)) && (mbFaced || (mOOptions.Fight && StaysPut))
                    && (Time.unscaledTime - mfFacedAt > 0.3f || (mOOptions.Fight && StaysPut))
                    && Time.unscaledTime - mOSession.InGameSince > 6f && lbAfterKill && lbAfterFight) || mbNoCreature
                : (!mOOptions.HasTele || mbApproached) && (!mOOptions.Face || (mbFaced && Time.unscaledTime - mfFacedAt > 2f));

            if (!lbReady)
                return;

            mbShotDone = true;
            mfNextBurst = Time.unscaledTime + 0.4f;

            if (mOSession.Avatar != null)
                Debug.Log("[Coop] avatar before the shot: " + mOSession.Avatar.Describe() + "; " + mOSession.Avatar.Motion());

            if (mOOptions.Creature && miTargetIndex >= 0)
            {
                UWCritter lOTarget = UWCritter.AtIndex(miTargetIndex);

                if (lOTarget != null)
                    Debug.Log("[Coop] creature " + miTargetIndex + " before the shot: at " + lOTarget.transform.position + ", animation " + lOTarget.Record.Animation
                        + " frame " + lOTarget.Record.Frame + ", hit points " + lOTarget.Record.HitPoints + ", goal " + lOTarget.Record.Goal);
            }

            try
            {
                string lsDirectory = System.IO.Path.GetDirectoryName(mOOptions.ShotPath);

                if (!string.IsNullOrEmpty(lsDirectory))
                    System.IO.Directory.CreateDirectory(lsDirectory);

                CoopShot.Take(mOOptions.ShotPath);
                Debug.Log("[Coop] screenshot requested: " + mOOptions.ShotPath);
            }
            catch (Exception lOError)
            {
                Debug.LogWarning("[Coop] screenshot failed: " + lOError.Message);
            }
        }
    }
}
