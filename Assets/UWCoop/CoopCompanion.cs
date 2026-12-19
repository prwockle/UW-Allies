using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport;
using UWDataImport.UWData;

namespace UWCoop
{
    // The companion (-coop-companion): a second player with no window and nobody at its keys, for filming the other
    // character. It joins like any player, walks with the game's own movement and strikes with the game's own attack. The
    // other player's chat gives the orders:
    //   1   wander about near where it was told to, stopping now and then to turn around and look another way
    //   2   walk to the nearest hostile creature and fight it, then the next, until none is left on the level
    //   3   take the other player to a fight: the next level with hostile creatures, a few steps from a group of them
    // It draws itself a figure and colors each time it joins, as a player choosing a look would.
    // It keeps itself healthy (a film double that dies is no use), never steps onto stairs, into a pit or a teleport (the
    // other player would be pulled after it) and quits by itself when the other player's game is gone.
    public sealed class CoopCompanion : MonoBehaviour
    {
        private enum Order { Stand, Wander, Hunt }

        private enum Stroll { Walk, Rest, Turn, Look }

        private const int Tiles = UWWorldScale.TilesPerAxis;
        private const int Longsword = 0x05;

        // Floor heights: 16 to a height step. One step up is walked; down, up to three.
        private const int StepUp = 16;
        private const int StepDown = 48;

        // How far from the spot it was told at it wanders, in tiles.
        private const int WanderReach = 5;

        private static readonly int[] StepX = { 0, 1, 0, -1 };
        private static readonly int[] StepY = { 1, 0, -1, 0 };

        // Each kind of blow strikes at its own height, so the three in turn find low and high creatures too.
        private static readonly AttackTypes[] Blows = { AttackTypes.Slash, AttackTypes.Slash, AttackTypes.Hack, AttackTypes.Stab };

        // The movement's input while the companion runs: walk at a given speed, or stand.
        private sealed class Walker : IUWMovementInput
        {
            public int Speed;

            public bool ReadEasyMovement()
            {
                return false;
            }

            public void BuildCommand(UWPlayerMotion pOMotion, bool pbEasyHeld, UWMotionStepper pOStepper)
            {
                if (Speed <= 0)
                    return;

                pOMotion.MotionCommand = UWPlayerMotion.Command.Walk;
                pOMotion.Walk = Speed;
            }

            public void EndWalk()
            {
            }
        }

        private readonly Walker mOWalker = new Walker();

        private CoopSession mOSession;
        private Order meOrder = Order.Stand;
        private bool mbArrived;
        private float mfInSince = -1f;

        private bool mbMet;
        private float mfAloneSince;

        private int miLevel = -1;
        private float mfSettledAt;

        // The route being walked, and the spread it was found in (the tile each tile was reached from, and how far).
        private List<UWTilePos> mORoute;
        private int miStep;
        private readonly int[] miFrom = new int[Tiles * Tiles];
        private readonly int[] miFar = new int[Tiles * Tiles];
        private readonly List<int> mOReached = new List<int>();
        private readonly Dictionary<int, UWDoor> mODoors = new Dictionary<int, UWDoor>();

        private Vector3 mOStuckFrom;
        private float mfStuckCheckAt;
        private int miStuck;
        private float mfNextDoor;

        private Stroll meStroll;
        private bool mbAnchorDue;
        private UWTilePos mOAnchor;
        private float mfPhaseUntil;
        private float mfPauseAt;
        private float mfTurnTo;

        private UWCritter mOTarget;
        private readonly HashSet<int> mOGivenUp = new HashSet<int>();
        private float mfNextPlan;
        private float mfNextBlow;
        private float mfNextHop;
        private int miBlows;
        private int miBlowsOnTarget;
        private int miUnhurt;
        private int miLastHitPoints;
        private bool mbHunting;

        private bool mbFightDue;
        private int miFightLevel = -1;
        private float mfCallAt;

        private void Start()
        {
            mfAloneSince = Time.unscaledTime;
            Debug.Log("[Coop] companion: waiting to get in");
        }

        private void Update()
        {
            // Nobody watches this copy: a steady frame rate is enough and leaves the machine to the other one.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            AudioListener.volume = 0f;

            mOWalker.Speed = 0;

            if (mOSession == null)
            {
                mOSession = CoopSession.Instance;

                if (mOSession != null)
                    mOSession.ChatHeard += fHeard;

                return;
            }

            fLeaveWhenAlone();

            if (!fReady(out UWLevelLoader lOLoader))
                return;

            fStayAlive();

            if (lOLoader.CurrentLevelIndex != miLevel)
            {
                miLevel = lOLoader.CurrentLevelIndex;
                mfSettledAt = Time.unscaledTime + 3f;
                mOGivenUp.Clear();
                mOTarget = null;
                mbAnchorDue = true;
                fForgetRoute();
            }

            if (Time.unscaledTime < mfSettledAt)
                return;

            if (mbFightDue)
            {
                mbFightDue = false;
                fTakeToAFight(lOLoader);

                return;
            }

            // A fight on the level both are on: the other player is asked over (on another one they follow by themselves).
            if (mfCallAt > 0f && Time.unscaledTime >= mfCallAt)
            {
                mfCallAt = 0f;
                mOSession.Say("/bring");
            }

            if (meOrder == Order.Wander)
                fWander(lOLoader);
            else if (meOrder == Order.Hunt)
                fHunt(lOLoader);
        }

        private void OnDestroy()
        {
            if (mOSession != null)
                mOSession.ChatHeard -= fHeard;

            if (UWPlayerMovement.ScriptedInput == mOWalker)
                UWPlayerMovement.ScriptedInput = null;
        }

        // ------------------------------------------------------------------ coming and going

        private void fHeard(string psText)
        {
            Order leOrder;

            switch (psText.Trim())
            {
                case "1":
                    leOrder = Order.Wander;
                    break;

                case "2":
                    leOrder = Order.Hunt;
                    break;

                case "3":
                    // It goes there and waits for the next order.
                    leOrder = Order.Stand;
                    mbFightDue = true;
                    break;

                default:
                    return;
            }

            meOrder = leOrder;
            mbAnchorDue = true;
            mbHunting = false;
            mOTarget = null;
            mOGivenUp.Clear();
            mfNextPlan = 0f;
            fForgetRoute();
            Debug.Log("[Coop] companion: order " + leOrder);
        }

        // No window to close: the companion goes when the other player has gone (or never turned up).
        private void fLeaveWhenAlone()
        {
            // (A menu on the other side stops the poses, not the connection.)
            if (mOSession.HelloOk)
            {
                mbMet = true;
                mfAloneSince = Time.unscaledTime;

                return;
            }

            if (Time.unscaledTime - mfAloneSince > (mbMet ? 30f : 240f))
            {
                Debug.Log("[Coop] companion: nobody there, quitting");
                Application.Quit();
            }
        }

        private bool fReady(out UWLevelLoader pOLoader)
        {
            pOLoader = UWScene.LevelLoader;

            bool lbIn = mOSession.InGame && mOSession.HelloOk && mOSession.PartnerInWorld && mOSession.Join.InWorld
                && UWScene.Player != null && pOLoader != null && pOLoader.CurrentLevel != null && CoopGame.Vitals != null;

            if (!lbIn)
            {
                mfInSince = -1f;

                return false;
            }

            if (mfInSince < 0f)
                mfInSince = Time.unscaledTime;

            if (!mbArrived && Time.unscaledTime - mfInSince < 3f)
                return false;

            if (!mbArrived)
                fArrive(pOLoader);

            return true;
        }

        private void fArrive(UWLevelLoader pOLoader)
        {
            mbArrived = true;
            UWPlayerMovement.ScriptedInput = mOWalker;

            // The unattended start's key tap had let input through without focus: shut again.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.ResetAndDisableNonBackgroundDevices;

            // A film double: every skill at its best, so the blows land, and a sword to swing.
            UWPlayerVitals lOVitals = CoopGame.Vitals;

            for (int liSkill = 0; liSkill < UWPlayerVitals.SkillNumberCount; liSkill++)
                lOVitals.SetSkillByNumber(liSkill, UWPlayerVitals.MaxSkillValue);

            fTakeSword(pOLoader);
            fDress(pOLoader);
            mOSession.Say("Ready. 1: wander. 2: hunt. 3: take us to a fight.");
        }

        // A look drawn by lot, as a player would choose one: a person of either game (one whose colors can be changed,
        // where there is such), a size and most parts in a color of their own. -coop-look on the command line wins.
        private void fDress(UWLevelLoader pOLoader)
        {
            if (mOSession.Options.Look != null)
                return;

            DataImport lOData = pOLoader.UWDataImporter;
            List<CoopLook.Choice> lOChoices = CoopLook.Choices(lOData, CoopGame.IsUw2, CoopLook.RaceHuman);

            // Not the other player's own figure, nor the one everybody starts as.
            int liTheirs = mOSession.RemoteLook != null ? mOSession.RemoteLook.ObjectId : 0;
            int liUsual = CoopLook.DefaultObjectId(CoopGame.IsUw2, CoopGame.IsFemale);

            lOChoices.RemoveAll(lOChoice => lOChoice.ObjectId == liTheirs || lOChoice.ObjectId == liUsual);

            List<CoopLook.Choice> lOColorable = lOChoices.FindAll(lOChoice => CoopColours.FigureParts(lOData, CoopGame.IsUw2, lOChoice.ObjectId) != null);

            if (lOColorable.Count > 0)
                lOChoices = lOColorable;

            if (lOChoices.Count == 0)
                return;

            CoopLook lOLook = new CoopLook
            {
                ObjectId = lOChoices[Random.Range(0, lOChoices.Count)].ObjectId,
                Size = (byte)Random.Range(0, 3)
            };

            int[] liParts = { CoopColours.Hair, CoopColours.Armour, CoopColours.Top, CoopColours.Sleeves, CoopColours.Legs, CoopColours.Boots, CoopColours.Trim };

            foreach (int liPart in liParts)
            {
                if (Random.value < 0.25f)
                    continue;

                lOLook.Colours[liPart] = new CoopPartColour
                {
                    Hue = (byte)Random.Range(1, CoopColours.HueSteps + 1),
                    Saturation = (byte)(CoopPartColour.Drawn + Random.Range(-2, 5)),
                    Brightness = (byte)(CoopPartColour.Drawn + Random.Range(-3, 4))
                };
            }

            mOSession.Wear(lOLook);
        }

        private static void fTakeSword(UWLevelLoader pOLoader)
        {
            UWInventoryModel lOInventory = CoopGame.WeaponHand(out UWArmorItemMap.BodySlot leSlot);

            if (lOInventory == null || lOInventory.GetEquipped(leSlot) != null)
                return;

            UWObject lOSword = UWObjectFactory.Create(Longsword, pOLoader.UWDataImporter);

            if (lOSword == null)
                return;

            lOSword.WasSpawned = true;
            lOSword.SlotIndex = pOLoader.CurrentLevel.TakeStaticSlot();
            lOSword.Link = 0;
            lOInventory.TryEquip(lOSword, leSlot, out UWObject _);
        }

        private static void fDraw(bool pbDrawn)
        {
            if (CoopGame.WeaponDrawn == pbDrawn)
                return;

            if (CoopGame.IsUw2)
            {
                PropertyInfo lOCommand = typeof(UWGameScreenUw2).GetProperty("Command", BindingFlags.Static | BindingFlags.Public);

                if (lOCommand != null && lOCommand.GetSetMethod(true) != null)
                    lOCommand.GetSetMethod(true).Invoke(null, new object[] { pbDrawn ? UWGameScreenUw2.CommandEnum.Fight : UWGameScreenUw2.CommandEnum.None });
            }
            else if (UWScene.Interaction != null)
            {
                UWScene.Interaction.IsCombatModeActive = pbDrawn;
            }
        }

        private static void fStayAlive()
        {
            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (lOVitals.CurrentHP > 0 && (lOVitals.CurrentHP < lOVitals.MaxHP || lOVitals.Poison > 0))
                lOVitals.ApplyConversationValues(lOVitals.Hunger, lOVitals.MaxHP, lOVitals.CurrentMana, 0);
        }

        // ------------------------------------------------------------------ 1: wandering

        private void fWander(UWLevelLoader pOLoader)
        {
            fDraw(false);

            float lfNow = Time.unscaledTime;

            if (mbAnchorDue)
            {
                mbAnchorDue = false;
                mOAnchor = fHere();
                meStroll = Stroll.Rest;
                mfPhaseUntil = lfNow + 0.5f;
            }

            switch (meStroll)
            {
                case Stroll.Walk:
                    // Now and then it stops part way, as someone with nowhere to be does.
                    if (lfNow >= mfPauseAt || fWalk(pOLoader, UWPlayerMotion.WalkSlow) || miStuck >= 2)
                    {
                        meStroll = Stroll.Rest;
                        mfPhaseUntil = lfNow + Random.Range(0.8f, 2.5f);
                        mOWalker.Speed = 0;
                        fForgetRoute();
                    }

                    break;

                case Stroll.Rest:
                    if (lfNow >= mfPhaseUntil)
                    {
                        mfTurnTo = fYaw() + Random.Range(90f, 270f);
                        meStroll = Stroll.Turn;
                    }

                    break;

                case Stroll.Turn:
                    if (fTurnTowards(mfTurnTo, 120f) < 2f)
                    {
                        meStroll = Stroll.Look;
                        mfPhaseUntil = lfNow + Random.Range(0.8f, 2f);
                    }

                    break;

                case Stroll.Look:
                    if (lfNow >= mfPhaseUntil)
                        fNewStroll(pOLoader);

                    break;
            }
        }

        private void fNewStroll(UWLevelLoader pOLoader)
        {
            fSpread(pOLoader, fHere());

            List<int> lOChoices = new List<int>();

            foreach (int liAt in mOReached)
            {
                if (miFar[liAt] >= 2 && miFar[liAt] <= 7
                    && Mathf.Abs((liAt % Tiles) - mOAnchor.X) <= WanderReach && Mathf.Abs((liAt / Tiles) - mOAnchor.Y) <= WanderReach)
                    lOChoices.Add(liAt);
            }

            if (lOChoices.Count == 0)
            {
                // Nowhere to go from here: look around again.
                meStroll = Stroll.Rest;
                mfPhaseUntil = Time.unscaledTime + 1f;

                return;
            }

            fTake(fRouteTo(lOChoices[Random.Range(0, lOChoices.Count)]));
            meStroll = Stroll.Walk;
            mfPauseAt = Time.unscaledTime + Random.Range(4f, 10f);
        }

        // ------------------------------------------------------------------ 2: hunting

        private bool fIsEnemy(UWCritter pOCritter)
        {
            return pOCritter != null && pOCritter.Index > 1 && pOCritter.Record != null && pOCritter.Record.HitPoints > 0
                && pOCritter.Record.Attitude == UWNpc.AttitudeHostile && !mOGivenUp.Contains(pOCritter.Index);
        }

        private void fHunt(UWLevelLoader pOLoader)
        {
            float lfNow = Time.unscaledTime;

            if (mOTarget != null && !fIsEnemy(mOTarget))
            {
                mOTarget = null;
                mfNextPlan = 0f;
            }

            if (lfNow >= mfNextPlan)
            {
                mfNextPlan = lfNow + 1f;
                fPlanHunt(pOLoader);
            }

            if (mOTarget == null)
                return;

            fDraw(true);

            Vector3 lOAt = mOTarget.transform.position;
            float lfAway = fFlat(lOAt - UWScene.Player.transform.position).magnitude;

            if (lfAway <= UWWorldScale.TileSize * 1.1f && (mORoute == null || mORoute.Count - miStep <= 2))
            {
                fFight(lOAt, lfAway);

                return;
            }

            bool lbAtEnd = fWalk(pOLoader, UWPlayerMotion.WalkRun);

            // At the route's end and not yet in reach (it stands off its tile's middle): straight at it.
            if (lbAtEnd && mORoute != null && fTurnTowards(fYawTo(lOAt), 270f) < 40f)
                mOWalker.Speed = UWPlayerMotion.WalkRun;

            if (miStuck >= 2 && mORoute != null && miStep < mORoute.Count)
                fHop(pOLoader, mORoute[miStep]);
        }

        private void fFight(Vector3 pOAt, float pfAway)
        {
            float lfOff = fTurnTowards(fYawTo(pOAt), 360f);

            // Too close and the blow goes past it: the next step back is the creature's own to take.
            if (pfAway > UWWorldScale.TileSize * 0.8f && lfOff < 30f)
                mOWalker.Speed = UWPlayerMotion.WalkSlow;

            miStuck = 0;

            float lfNow = Time.unscaledTime;

            if (lfNow < mfNextBlow || lfOff > 15f)
                return;

            mfNextBlow = lfNow + 1.4f;

            int liHitPoints = mOTarget.Record.HitPoints;

            miUnhurt = liHitPoints < miLastHitPoints ? 0 : miUnhurt + 1;
            miLastHitPoints = liHitPoints;

            AttackTypes leKind = Blows[miBlows++ % Blows.Length];

            if (CoopGame.IsUw2)
            {
                UWAttackUw2 lOAttack = UWWorldViewUw2.Current != null ? UWWorldViewUw2.Current.GetComponent<UWAttackUw2>() : null;

                if (lOAttack != null)
                    lOAttack.CoopStrike(leKind);
            }
            else if (UWScene.Interaction != null)
            {
                UWScene.Interaction.CoopStrike(leKind);
            }

            // Out of the swing's reach for good (too high, too low, round a corner): one blow that cannot miss.
            if (miUnhurt >= 6 && mOTarget.Damageable != null)
            {
                miUnhurt = 0;
                Debug.Log("[Coop] companion: creature " + mOTarget.Index + " cannot be reached by swinging, struck directly");
                UWScene.World.Damage(UWWorld.TargetOf(mOTarget, mOTarget.Damageable), UWBlow.PlayerBlow(8));
            }

            // One that cannot be hurt at all is left alone.
            if (++miBlowsOnTarget > 60)
            {
                Debug.Log("[Coop] companion: giving up on creature " + mOTarget.Index);
                mOGivenUp.Add(mOTarget.Index);
                mOTarget = null;
                mfNextPlan = 0f;
            }
        }

        // The hostile creature with the shortest walk; where none can be walked to (a locked door, water), the nearest one,
        // reached by hopping next to it.
        private void fPlanHunt(UWLevelLoader pOLoader)
        {
            UWTilePos lOHere = fHere();

            fSpread(pOLoader, lOHere);

            UWCritter lOBest = null;
            UWCritter lONearest = null;
            int liBestGoal = -1;
            int liBestFar = int.MaxValue;
            float lfNearest = float.MaxValue;
            int liTargetGoal = -1;

            foreach (UWCritter lOCritter in UWCritter.Active)
            {
                if (!fIsEnemy(lOCritter))
                    continue;

                Vector3 lOAt = lOCritter.transform.position;
                float lfAway = fFlat(lOAt - UWScene.Player.transform.position).magnitude;

                if (lfAway < lfNearest)
                {
                    lfNearest = lfAway;
                    lONearest = lOCritter;
                }

                int liGoal = fReachedBeside(UWTileQueries.WorldToTile(lOAt.x, lOAt.z));

                if (liGoal < 0)
                    continue;

                if (lOCritter == mOTarget)
                    liTargetGoal = liGoal;

                if (miFar[liGoal] < liBestFar)
                {
                    liBestFar = miFar[liGoal];
                    liBestGoal = liGoal;
                    lOBest = lOCritter;
                }
            }

            if (lONearest == null)
            {
                if (mbHunting)
                    mOSession.Say("Nothing hostile left on this level.");
                else
                    mOSession.Say("I see nothing hostile on this level.");

                meOrder = Order.Stand;
                mOTarget = null;
                fDraw(false);
                fForgetRoute();

                return;
            }

            mbHunting = true;

            // Stays with its quarry unless another is clearly closer.
            if (liTargetGoal >= 0 && liBestFar + 3 >= miFar[liTargetGoal])
            {
                lOBest = mOTarget;
                liBestGoal = liTargetGoal;
            }

            if (lOBest != null)
            {
                fSetTarget(lOBest);
                fTake(fRouteTo(liBestGoal));

                return;
            }

            fSetTarget(lONearest);
            fForgetRoute();

            Vector3 lOBody = lONearest.transform.position;

            if (fFlat(lOBody - UWScene.Player.transform.position).magnitude > UWWorldScale.TileSize * 1.1f)
                fHop(pOLoader, fBeside(pOLoader, UWTileQueries.WorldToTile(lOBody.x, lOBody.z)));
        }

        private void fSetTarget(UWCritter pOCritter)
        {
            if (mOTarget == pOCritter)
                return;

            mOTarget = pOCritter;
            miBlowsOnTarget = 0;
            miUnhurt = 0;
            miLastHitPoints = pOCritter.Record.HitPoints;
            Debug.Log("[Coop] companion: after creature " + pOCritter.Index);
        }

        private void fHop(UWLevelLoader pOLoader, UWTilePos pOTile)
        {
            if (Time.unscaledTime < mfNextHop)
                return;

            mfNextHop = Time.unscaledTime + 4f;
            miStuck = 0;
            Debug.Log("[Coop] companion: hopping to tile (" + pOTile.X + "," + pOTile.Y + ")");
            pOLoader.TeleportTo(pOLoader.CurrentLevelIndex, pOTile.X, pOTile.Y);
            fForgetRoute();
        }

        // An open tile next to this one to stand on; the tile itself where there is none.
        private UWTilePos fBeside(UWLevelLoader pOLoader, UWTilePos pOTile)
        {
            for (int liSide = 0; liSide < 4; liSide++)
            {
                int liX = pOTile.X + StepX[liSide];
                int liY = pOTile.Y + StepY[liSide];

                if (fCanStep(pOLoader, pOLoader.CurrentLevel, pOLoader.CurrentLevelIndex, liX, liY, pOTile.X, pOTile.Y)
                    && fSafe(pOLoader, pOLoader.CurrentLevel, pOLoader.CurrentLevelIndex, liX, liY))
                    return new UWTilePos(liX, liY);
            }

            return pOTile;
        }

        // ------------------------------------------------------------------ 3: to a fight

        // The first one here or deeper, then one level further each time it is asked.
        private void fTakeToAFight(UWLevelLoader pOLoader)
        {
            List<UWLevel> lOLevels = pOLoader.UWDataImporter.Levels;
            int liHere = pOLoader.CurrentLevelIndex;
            int liFirst = miFightLevel < 0 ? liHere : miFightLevel + 1;

            for (int liTried = 0; liTried < lOLevels.Count; liTried++)
            {
                int liLevel = (liFirst + liTried) % lOLevels.Count;

                if (lOLevels[liLevel] == null || !fFindFight(pOLoader, lOLevels[liLevel], liLevel, out UWTilePos lOStand))
                    continue;

                miFightLevel = liLevel;
                Debug.Log("[Coop] companion: to a fight on level index " + liLevel + ", tile (" + lOStand.X + "," + lOStand.Y + ")");
                mOSession.Say("There is a fight this way.");
                // Through the world, as a trap does, so the host is asked first when it is another level (CoopLevelGate).
                UWWorld.Of(pOLoader).TeleportTo(liLevel, lOStand.X, lOStand.Y);
                fForgetRoute();
                mfCallAt = liLevel == liHere ? Time.unscaledTime + 1.5f : 0f;

                return;
            }

            mOSession.Say("I know of nowhere with a fight.");
        }

        // A spot a few steps (on foot, no door between) from two or more hostile creatures, none of them right beside it.
        private bool fFindFight(UWLevelLoader pOLoader, UWLevel pOLevel, int piLevel, out UWTilePos pOStand)
        {
            pOStand = default;

            Dictionary<int, int> lOFoes = new Dictionary<int, int>(); // tile -> kind

            for (int liY = 1; liY < Tiles - 1; liY++)
            {
                for (int liX = 1; liX < Tiles - 1; liX++)
                {
                    UWTile lOTile = pOLevel.GetTile(liX, liY);

                    if (lOTile == null || lOTile.ObjectsInTile == null)
                        continue;

                    foreach (UWObject lOObject in lOTile.ObjectsInTile)
                    {
                        if (lOObject is UWNpc lONpc && lONpc.ID >= 0x40 && lONpc.ID < 0x7F && lONpc.HitPoints > 0
                            && lONpc.NPCAttitude == UWNpc.AttitudeHostile)
                            lOFoes[(liY * Tiles) + liX] = lONpc.ID;
                    }
                }
            }

            mODoors.Clear();

            int liBestScore = 0;
            List<int> lOAround = new List<int>();
            Dictionary<int, int> lOSteps = new Dictionary<int, int>();
            HashSet<int> lOKinds = new HashSet<int>();

            foreach (int liFoe in lOFoes.Keys)
            {
                lOAround.Clear();
                lOSteps.Clear();
                lOKinds.Clear();
                lOAround.Add(liFoe);
                lOSteps[liFoe] = 0;

                int liCount = 0;

                // Out from the creature over the ground it can be walked to from (each step taken the other way round).
                for (int liRead = 0; liRead < lOAround.Count; liRead++)
                {
                    int liAt = lOAround[liRead];

                    if (lOFoes.TryGetValue(liAt, out int liKind))
                    {
                        liCount++;
                        lOKinds.Add(liKind);
                    }

                    if (lOSteps[liAt] >= 9)
                        continue;

                    for (int liSide = 0; liSide < 4; liSide++)
                    {
                        int liX = (liAt % Tiles) + StepX[liSide];
                        int liY = (liAt / Tiles) + StepY[liSide];
                        int liNext = (liY * Tiles) + liX;

                        if (liX < 1 || liY < 1 || liX >= Tiles - 1 || liY >= Tiles - 1 || lOSteps.ContainsKey(liNext)
                            || !fSafe(pOLoader, pOLevel, piLevel, liX, liY)
                            || !fCanStep(pOLoader, pOLevel, piLevel, liX, liY, liAt % Tiles, liAt / Tiles))
                            continue;

                        lOSteps[liNext] = lOSteps[liAt] + 1;
                        lOAround.Add(liNext);
                    }
                }

                int liScore = (Mathf.Min(liCount, 4) * 10) + Mathf.Min(lOKinds.Count, 3);

                if (liCount < 2 || liScore <= liBestScore)
                    continue;

                int liStand = -1;

                foreach (int liAt in lOAround)
                {
                    int liStep = lOSteps[liAt];

                    if (liStep < 5 || (liStand >= 0 && Mathf.Abs(liStep - 7) >= Mathf.Abs(lOSteps[liStand] - 7)))
                        continue;

                    bool lbClear = true;

                    foreach (int liOther in lOFoes.Keys)
                        lbClear &= Mathf.Max(Mathf.Abs((liOther % Tiles) - (liAt % Tiles)), Mathf.Abs((liOther / Tiles) - (liAt / Tiles))) >= 4;

                    if (lbClear)
                        liStand = liAt;
                }

                if (liStand < 0)
                    continue;

                liBestScore = liScore;
                pOStand = new UWTilePos(liStand % Tiles, liStand / Tiles);
            }

            return liBestScore > 0;
        }

        // ------------------------------------------------------------------ the level on foot

        private static UWTilePos fHere()
        {
            Vector3 lOAt = UWScene.Player.transform.position;

            return UWTileQueries.WorldToTile(lOAt.x, lOAt.z);
        }

        // Every tile that can be walked to from here, breadth first.
        private void fSpread(UWLevelLoader pOLoader, UWTilePos pOFrom)
        {
            mODoors.Clear();

            for (int liAt = 0; liAt < miFrom.Length; liAt++)
                miFrom[liAt] = -1;

            mOReached.Clear();

            int liStart = (pOFrom.Y * Tiles) + pOFrom.X;

            miFrom[liStart] = liStart;
            miFar[liStart] = 0;
            mOReached.Add(liStart);

            // The list is the queue: it grows behind the read position.
            for (int liRead = 0; liRead < mOReached.Count; liRead++)
            {
                int liAt = mOReached[liRead];
                int liX = liAt % Tiles;
                int liY = liAt / Tiles;

                for (int liSide = 0; liSide < 4; liSide++)
                {
                    int liToX = liX + StepX[liSide];
                    int liToY = liY + StepY[liSide];

                    if (liToX < 1 || liToY < 1 || liToX >= Tiles - 1 || liToY >= Tiles - 1)
                        continue;

                    int liTo = (liToY * Tiles) + liToX;

                    if (miFrom[liTo] >= 0 || !fCanStep(pOLoader, pOLoader.CurrentLevel, pOLoader.CurrentLevelIndex, liX, liY, liToX, liToY))
                        continue;

                    miFrom[liTo] = liAt;
                    miFar[liTo] = miFar[liAt] + 1;
                    mOReached.Add(liTo);
                }
            }
        }

        // The tile, or the shortest to walk to of the four beside it; -1 where the spread reached none.
        private int fReachedBeside(UWTilePos pOTile)
        {
            int liOn = (pOTile.Y * Tiles) + pOTile.X;

            if (miFrom[liOn] >= 0)
                return liOn;

            int liBest = -1;

            for (int liSide = 0; liSide < 4; liSide++)
            {
                int liX = pOTile.X + StepX[liSide];
                int liY = pOTile.Y + StepY[liSide];

                if (liX < 0 || liY < 0 || liX >= Tiles || liY >= Tiles)
                    continue;

                int liAt = (liY * Tiles) + liX;

                if (miFrom[liAt] >= 0 && (liBest < 0 || miFar[liAt] < miFar[liBest]))
                    liBest = liAt;
            }

            return liBest;
        }

        private List<UWTilePos> fRouteTo(int piGoal)
        {
            List<UWTilePos> lORoute = new List<UWTilePos>();

            for (int liAt = piGoal; ; liAt = miFrom[liAt])
            {
                lORoute.Add(new UWTilePos(liAt % Tiles, liAt / Tiles));

                if (miFrom[liAt] == liAt)
                    break;
            }

            lORoute.Reverse();

            return lORoute;
        }

        private bool fCanStep(UWLevelLoader pOLoader, UWLevel pOLevel, int piLevel, int piX, int piY, int piToX, int piToY)
        {
            UWTile lOFrom = pOLevel.GetTile(piX, piY);
            UWTile lOTo = pOLevel.GetTile(piToX, piToY);

            if (lOFrom == null || lOTo == null || lOTo.TileType == UWTile.TileTypeEnum.solid)
                return false;

            int liOut = UWTilePath.GetSide(piX, piY, piToX, piToY);
            int liIn = UWTilePath.GetOppositeSide(liOut);

            if (!UWTilePath.AllowsEdge(lOFrom, liOut) || !UWTilePath.AllowsEdge(lOTo, liIn))
                return false;

            int liRise = fEdgeHeight(lOTo, liIn) - fEdgeHeight(lOFrom, liOut);

            return liRise <= StepUp && liRise >= -StepDown && fSafe(pOLoader, pOLevel, piLevel, piToX, piToY);
        }

        // The floor's height where a tile is left or entered.
        private static int fEdgeHeight(UWTile pOTile, int piSide)
        {
            int liLow = pOTile.FloorHeight;
            int liRise = pOTile.Slope;
            int liHigh;
            int liOpposite;

            switch (pOTile.TileType)
            {
                case UWTile.TileTypeEnum.slope_n: liHigh = UWTilePath.SideNorth; liOpposite = UWTilePath.SideSouth; break;
                case UWTile.TileTypeEnum.slope_s: liHigh = UWTilePath.SideSouth; liOpposite = UWTilePath.SideNorth; break;
                case UWTile.TileTypeEnum.slope_e: liHigh = UWTilePath.SideEast; liOpposite = UWTilePath.SideWest; break;
                case UWTile.TileTypeEnum.slope_w: liHigh = UWTilePath.SideWest; liOpposite = UWTilePath.SideEast; break;
                default: return liLow;
            }

            if (piSide == liHigh)
                return liLow + liRise;

            return piSide == liOpposite ? liLow : liLow + (liRise / 2);
        }

        // Whether the companion may stand there: no lava, no water without a bridge, no way to another level, no door it
        // cannot open.
        private bool fSafe(UWLevelLoader pOLoader, UWLevel pOLevel, int piLevel, int piX, int piY)
        {
            UWTile pOTile = pOLevel.GetTile(piX, piY);

            if (pOTile == null || pOTile.TileType == UWTile.TileTypeEnum.solid)
                return false;

            bool lbBridge = false;

            if (pOTile.ObjectsInTile != null)
            {
                foreach (UWObject lOObject in pOTile.ObjectsInTile)
                {
                    if (lOObject == null)
                        continue;

                    if (lOObject.ID == UWObjectMechanics.BridgeObjectId && !lOObject.IsHidden)
                        lbBridge = true;

                    // A trigger (object ids 416 to 447) that leads off this level is stairs or a pit.
                    if (lOObject.ID >= 0x1A0 && lOObject.ID <= 0x1BF && fLeavesLevel(pOLevel, piLevel, lOObject))
                        return false;

                    // A portcullis or a secret door, closed.
                    if (lOObject.ID == 0x146 || lOObject.ID == 0x147)
                        return false;

                    // On a level that is not built there is no door to open: a closed one stops the way.
                    if (piLevel != pOLoader.CurrentLevelIndex && lOObject.ID >= 0x140 && lOObject.ID <= 0x147)
                        return false;

                    // Any other door (object ids 320 to 335): kept for the walk to open.
                    if (piLevel == pOLoader.CurrentLevelIndex && lOObject.ID >= 0x140 && lOObject.ID <= 0x14F
                        && pOLoader.TryGetEntity(lOObject, out UWEntityInfo lOEntity) && lOEntity != null)
                    {
                        UWDoor lOFound = lOEntity.GetComponentInParent<UWDoor>();

                        if (lOFound != null)
                            mODoors[(piY * Tiles) + piX] = lOFound;
                    }
                }
            }

            if (!lbBridge && (pOLoader.TileQueries.IsLavaTile(pOTile) || pOLoader.TileQueries.IsWaterTile(pOTile)))
                return false;

            return !mODoors.TryGetValue((piY * Tiles) + piX, out UWDoor lODoor) || lODoor == null || !lODoor.IsClosed || !lODoor.IsLocked;
        }

        private static bool fLeavesLevel(UWLevel pOLevel, int piLevel, UWObject pOTrigger)
        {
            UWObject lOAt = pOTrigger;

            for (int liHop = 0; liHop < 8; liHop++)
            {
                lOAt = UWObjectMechanics.GetLinkedObject(lOAt, pOLevel.Masterlist);

                if (lOAt == null)
                    return false;

                if (lOAt.ID == UWTrapRules.TeleportTrapId && lOAt.ZPos != 0 && lOAt.ZPos - 1 != piLevel)
                    return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ feet

        private void fTake(List<UWTilePos> pORoute)
        {
            // A new plan for the same walk keeps the watch on being stuck.
            if (mORoute == null)
            {
                mOStuckFrom = UWScene.Player.transform.position;
                mfStuckCheckAt = Time.unscaledTime + 1.5f;
                miStuck = 0;
            }

            mORoute = pORoute;
            miStep = pORoute.Count > 1 ? 1 : 0;
        }

        private void fForgetRoute()
        {
            mORoute = null;
            miStep = 0;
            miStuck = 0;
        }

        // One frame along the route. True at its end (or without one).
        private bool fWalk(UWLevelLoader pOLoader, int piSpeed)
        {
            if (mORoute == null || miStep >= mORoute.Count)
                return true;

            UWTilePos lOTile = mORoute[miStep];
            Vector3 lOTo = fMiddle(pOLoader.CurrentLevel.GetTile(lOTile.X, lOTile.Y), lOTile);
            float lfAway = fFlat(lOTo - UWScene.Player.transform.position).magnitude;

            if (lfAway < UWWorldScale.TileSize * (miStep == mORoute.Count - 1 ? 0.25f : 0.35f))
                return ++miStep >= mORoute.Count;

            // A closed door on the way (in the tile ahead or the one stood in) is opened, as a player would.
            UWDoor lODoor = fClosedDoor(lOTile);

            if (lODoor == null)
                lODoor = fClosedDoor(fHere());

            if (lODoor != null && !lODoor.IsLocked && lfAway < UWWorldScale.TileSize * 1.3f)
            {
                if (Time.unscaledTime >= mfNextDoor && !lODoor.IsMoving)
                {
                    mfNextDoor = Time.unscaledTime + 2f;
                    lODoor.Open(UWTrapRules.Setter.Player);
                }

                mfStuckCheckAt = Time.unscaledTime + 1.5f;
                fTurnTowards(fYawTo(lOTo), 270f);

                return false;
            }

            if (fTurnTowards(fYawTo(lOTo), 270f) < 40f)
                mOWalker.Speed = piSpeed;

            if (Time.unscaledTime >= mfStuckCheckAt)
            {
                Vector3 lOAt = UWScene.Player.transform.position;

                miStuck = fFlat(lOAt - mOStuckFrom).magnitude < UWWorldScale.TileSize * 0.3f ? miStuck + 1 : 0;
                mOStuckFrom = lOAt;
                mfStuckCheckAt = Time.unscaledTime + 1.5f;
            }

            return false;
        }

        private UWDoor fClosedDoor(UWTilePos pOTile)
        {
            return mODoors.TryGetValue((pOTile.Y * Tiles) + pOTile.X, out UWDoor lODoor) && lODoor != null && lODoor.IsClosed ? lODoor : null;
        }

        // A tile's middle; on a diagonal one, the middle of its open half.
        private static Vector3 fMiddle(UWTile pOTile, UWTilePos pOAt)
        {
            float lfX = UWUnits.TileToWorldAxis(pOAt.X) + UWWorldScale.TileHalfSize;
            float lfZ = UWUnits.TileToWorldAxis(pOAt.Y) + UWWorldScale.TileHalfSize;
            float lfOff = UWWorldScale.TileSize * 0.2f;

            switch (pOTile.TileType)
            {
                case UWTile.TileTypeEnum.diagonal_se: lfX += lfOff; lfZ -= lfOff; break;
                case UWTile.TileTypeEnum.diagonal_sw: lfX -= lfOff; lfZ -= lfOff; break;
                case UWTile.TileTypeEnum.diagonal_ne: lfX += lfOff; lfZ += lfOff; break;
                case UWTile.TileTypeEnum.diagonal_nw: lfX -= lfOff; lfZ += lfOff; break;
            }

            return new Vector3(lfX, 0f, lfZ);
        }

        private static Vector3 fFlat(Vector3 pOVector)
        {
            return new Vector3(pOVector.x, 0f, pOVector.z);
        }

        private static float fYaw()
        {
            return UWScene.Player.transform.eulerAngles.y;
        }

        private static float fYawTo(Vector3 pOAt)
        {
            Vector3 lOAway = pOAt - UWScene.Player.transform.position;

            return Mathf.Atan2(lOAway.x, lOAway.z) * Mathf.Rad2Deg;
        }

        // Turns part of the way at so many degrees a second; returns how far is still to go.
        private static float fTurnTowards(float pfYaw, float pfRate)
        {
            float lfOff = Mathf.DeltaAngle(fYaw(), pfYaw);
            float lfTurn = Mathf.Clamp(lfOff, -pfRate * Time.unscaledDeltaTime, pfRate * Time.unscaledDeltaTime);
            UWPlayerMovement lOMovement = UWScene.Player.GetComponent<UWPlayerMovement>();

            if (lOMovement != null)
                lOMovement.TurnBy(lfTurn);

            return Mathf.Abs(lfOff - lfTurn);
        }
    }
}
