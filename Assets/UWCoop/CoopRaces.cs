using System;
using UnderworldRevisited;
using UWDataImport.UWData;

namespace UWCoop
{
    // THE RACES (per user 2026-12-08: "NEW RACES: 1. Goblin ... 2. Trilkhai"), beside the mountain folk (CoopMountainFolk):
    // the race question in both games' character creation offers Human, Dwarf, Goblin and Trilkhai; a goblin and a Trilkhai
    // first get a warning to answer Yes or No (UWCharacterGeneration.Stage.RaceWarning).
    //
    // GOBLINS start like the dwarves with a lot less intelligence, more dexterity and more vitality, wear no armour ("nothing
    // fits them") and play as one of the goblins of the games (the figures, the faces: CoopLook.Choices, CoopPortraits.All),
    // their paperdoll the front of that goblin (CoopBodies.WantsFigure). Their hands in the first-person view are the human's,
    // the skin green where the palette has a skin to turn (CoopRaceHands).
    //
    // THE TRILKHAI (the second game's leopard people, "Trilkhun" in its object names) walk on all fours - the figure is the
    // cat, so the eye is low (CoopEye) - and use neither armour nor weapons, speak to no one (the conversations refuse), run
    // faster and jump further. Their one weapon is the bite: a blow without a weapon with a bonus, and no hand in the
    // first-person view. They change their colours and nothing else of the looks: the figure, the face (the leopard's) and
    // the paperdoll (the cat's front) are the race's.
    public static class CoopRaces
    {
        public const byte Human = CoopLook.RaceHuman;
        public const byte MountainFolk = CoopLook.RaceMountainFolk;
        public const byte Goblin = CoopLook.RaceGoblin;
        public const byte Trilkhai = CoopLook.RaceTrilkhai;

        public static readonly string[] Names = { "Human", "Dwarf", "Goblin", "Trilkhai" };

        // Strength, dexterity, intelligence on the class's base values. The dwarf's are CoopMountainFolk's. The goblin: the
        // dwarf's strength, the dexterity not lowered but a little up, intelligence far down. The Trilkhai have no class to
        // change: their numbers are a sheet of their own (CoopTrilkhai).
        public static readonly int[][] Change = { null, CoopMountainFolk.Change, new[] { 3, 1, -6 }, null };

        // On the maximum vitality, at the creation and at every level.
        public static readonly int[] Vitality = { 0, 0, 5, 4 };

        // The warnings, the user's words.
        public static readonly string[] Warnings =
        {
            null,
            null,
            "Goblins cannot wear armor because nothing fits them, but they start with higher VITALITY and DEXTERITY. Play as a Goblin?",
            "Trilkhai walk on all fours and cannot use armor or weapons, and can't talk to NPCs. They rely on their natural abilities to survive. Play as a Trilkhai?"
        };

        public static readonly string[] WarningAnswers = { "Yes", "No" };

        // The Trilkhai's run and jump (the original's 16-bit products keep the speed below 1.24), the bite's addition to the
        // fist's damage (4 + strength / 6 + skill * 2 / 5).
        public const float TrilkhaiSpeed = 1.2f;
        public const float TrilkhaiJump = 1.35f;
        public const int BiteBonus = 4;

        // The weapons and the armour are the object ids below this in both games.
        private const int FirstNonGearId = 0x40;

        public static string Name(byte pyRace)
        {
            return pyRace < Names.Length ? Names[pyRace] : Names[0];
        }

        // The race of the player playing here.
        public static byte Local
        {
            get
            {
                CoopSession lOSession = CoopSession.Instance;

                return lOSession != null && lOSession.LocalLook != null ? lOSession.LocalLook.Race : Human;
            }
        }

        public static bool IsGoblin(CoopLook pOLook)
        {
            return pOLook != null && pOLook.Race == Goblin;
        }

        public static bool IsTrilkhai(CoopLook pOLook)
        {
            return pOLook != null && pOLook.Race == Trilkhai;
        }

        // The paperdoll is the figure's front, whatever the body: the goblins and the Trilkhai (no choice), the mountain folk
        // by default (CoopBodies.WantsFigure).
        public static bool FixedFigureBody(byte pyRace)
        {
            return pyRace == Goblin || pyRace == Trilkhai;
        }

        // The figure, the face and the body of the look are the race's to choose: the Trilkhai have none to choose.
        public static bool ChoosesFigure(byte pyRace)
        {
            return pyRace != Trilkhai;
        }

        public static bool ChoosesPortrait(byte pyRace)
        {
            return pyRace != Trilkhai;
        }

        public static bool ChoosesBody(byte pyRace)
        {
            return !FixedFigureBody(pyRace);
        }

        // ------------------------------------------------------------------ what the race cannot do

        // True: the local player's race cannot wear this thing here (UWInventoryModel.Fits). The goblins and the Trilkhai no
        // armour; the Trilkhai no weapon or shield in a hand either.
        public static bool CannotEquip(UWObject pOItem, UWArmorItemMap.BodySlot peSlot)
        {
            byte lyRace = Local;

            if (pOItem == null || (lyRace != Goblin && lyRace != Trilkhai))
                return false;

            switch (peSlot)
            {
                case UWArmorItemMap.BodySlot.Helmet:
                case UWArmorItemMap.BodySlot.Chest:
                case UWArmorItemMap.BodySlot.Gloves:
                case UWArmorItemMap.BodySlot.Legs:
                case UWArmorItemMap.BodySlot.Boots:
                    return true;
            }

            return lyRace == Trilkhai && pOItem.ID < FirstNonGearId;
        }

        // The conversations: a Trilkhai speaks to no one. Says why; true when it refuses.
        public static bool TalkRefused()
        {
            if (Local != Trilkhai)
                return false;

            CoopGame.Say("* Trilkhai can't talk to NPCs.");

            return true;
        }

        // No hand in the first-person view: the Trilkhai bite (UWWeaponView, the second game's weapon picture) - and
        // nobody's while the vanity camera shows them from outside.
        public static bool HidesHands => Local == Trilkhai || CoopVanity.IsOn;

        public static bool GreenHands => Local == Goblin;

        // ------------------------------------------------------------------ in the games

        public static void Install()
        {
            UWCharacterGeneration.CoopRaceQuestion = CoopMountainFolk.Question;
            UWCharacterGeneration.CoopRaceNames = Names;
            UWCharacterGeneration.CoopRaceAttributes = Change;
            UWCharacterGeneration.CoopRaceVitality = Vitality;
            UWCharacterGeneration.CoopRaceWarnings = Warnings;
            UWCharacterGeneration.CoopRaceWarningAnswers = WarningAnswers;
            // The Trilkhai have no class: a sheet of their own, which grows with the levels (CoopTrilkhai).
            UWCharacterGeneration.CoopRaceSheet = CoopTrilkhai.Sheet;
            UWCoopHooks.LevelsGained = CoopTrilkhai.Grow;
            UWCoopHooks.ClassShown = CoopTrilkhai.ClassShown;

            UWCoopHooks.CannotEquip = CannotEquip;
            UWCoopHooks.MaxHealthBonus = () => Vitality[Math.Min(Local, (byte)(Vitality.Length - 1))];
            UWCoopHooks.SpeedFactor = () => Local == Trilkhai ? TrilkhaiSpeed : 1f;
            UWCoopHooks.JumpFactor = () => Local == Trilkhai ? TrilkhaiJump : 1f;
            UWCoopHooks.UnarmedBonus = () => Local == Trilkhai ? BiteBonus : 0;
        }
    }
}
