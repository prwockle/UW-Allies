using System;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // THE TRILKHAI'S SHEET (per user 2026-12-10: "Let's just skip the class/skills screens for that race during character
    // creation. Base the race's starting stats/skills on the skills of a fightable version of that cat in the game, but
    // scaled down. Each level up just raises it closer to the pinnacle of that race.").
    //
    // The pinnacle is the second game's own Trilkhun, creature 0x57 (OBJECTS.DAT, its critter row): dexterity 25,
    // intelligence 10, attack 9, defence 14, and its claws' chance to hit, 12, which is the player's Unarmed. The row gives
    // it no strength at all (0), so that one number is chosen here: 24, the big cat's. A new Trilkhai has half of each
    // (rounded up) and gains an even share at every level, all of it by level 16. What shrines teach comes on top. The numbers
    // are written here rather than read, since the first game has no Trilkhun to read them from.
    public static class CoopTrilkhai
    {
        private const int LastLevel = 16;

        // The class the record keeps (it has to keep one); the screens show the race's name instead.
        private const int RecordClass = 0;

        private const int HighestAttribute = 30;

        public const int PinnacleStrength = 24;
        public const int PinnacleDexterity = 25;
        public const int PinnacleIntelligence = 10;
        public const int PinnacleAttack = 9;
        public const int PinnacleDefense = 14;
        public const int PinnacleUnarmed = 12;

        // Skills in the save's numbering: attack, defence, then the named ones.
        private const int AttackNumber = UWPlayerVitals.AttackSkillNumber;
        private const int DefenseNumber = UWPlayerVitals.DefenceSkillNumber;
        private const int UnarmedNumber = UWPlayerVitals.FirstNamedSkillNumber + (int)UWPlayerData.Skill.Unarmed;

        // The value at a level on the way from half the pinnacle (level 1) to the pinnacle (level 16).
        public static int At(int piPinnacle, int piLevel)
        {
            int liStart = (piPinnacle + 1) / 2;
            int liSteps = Math.Max(1, Math.Min(piLevel, LastLevel)) - 1;

            return liStart + (((piPinnacle - liStart) * liSteps) + ((LastLevel - 1) / 2)) / (LastLevel - 1);
        }

        // For the character creation: the sheet of a race that has its own, else null (the classes and their skills).
        public static UWRaceSheet Sheet(int piRace)
        {
            if (piRace != CoopRaces.Trilkhai)
                return null;

            int[] liSkills = new int[UWCharacterGeneration.SkillNumberCount];

            liSkills[AttackNumber] = At(PinnacleAttack, 1);
            liSkills[DefenseNumber] = At(PinnacleDefense, 1);
            liSkills[UnarmedNumber] = At(PinnacleUnarmed, 1);

            return new UWRaceSheet
            {
                Name = CoopRaces.Name(CoopRaces.Trilkhai),
                CharacterClass = RecordClass,
                Strength = At(PinnacleStrength, 1),
                Dexterity = At(PinnacleDexterity, 1),
                Intelligence = At(PinnacleIntelligence, 1),
                Skills = liSkills
            };
        }

        // The local player's class as the screens name it: the race's for a Trilkhai, null for everybody else.
        public static string ClassShown()
        {
            return CoopRaces.Local == CoopRaces.Trilkhai ? CoopRaces.Name(CoopRaces.Trilkhai) : null;
        }

        // The levels just gained (UWPlayerVitals, before the new maxima are worked out).
        public static void Grow(UWPlayerVitals pOVitals, int piFrom, int piTo)
        {
            if (pOVitals == null || CoopRaces.Local != CoopRaces.Trilkhai || piTo <= piFrom)
                return;

            int liStrength = At(PinnacleStrength, piTo) - At(PinnacleStrength, piFrom);

            pOVitals.CoopRaiseAttributes(liStrength, At(PinnacleDexterity, piTo) - At(PinnacleDexterity, piFrom),
                At(PinnacleIntelligence, piTo) - At(PinnacleIntelligence, piFrom), HighestAttribute);
            fRaise(pOVitals, AttackNumber, PinnacleAttack, piFrom, piTo);
            fRaise(pOVitals, DefenseNumber, PinnacleDefense, piFrom, piTo);
            fRaise(pOVitals, UnarmedNumber, PinnacleUnarmed, piFrom, piTo);
            fKeep(pOVitals, liStrength);

            Debug.Log("[Coop] trilkhai: level " + piTo + ": " + Describe(pOVitals));
        }

        public static string Describe(UWPlayerVitals pOVitals)
        {
            return "strength " + pOVitals.Strength + ", dexterity " + pOVitals.Dexterity + ", intelligence " + pOVitals.Intelligence
                + ", attack " + pOVitals.GetSkillByNumber(AttackNumber) + ", defence " + pOVitals.GetSkillByNumber(DefenseNumber)
                + ", unarmed " + pOVitals.GetSkillByNumber(UnarmedNumber);
        }

        private static void fRaise(UWPlayerVitals pOVitals, int piSkill, int piPinnacle, int piFrom, int piTo)
        {
            pOVitals.SetSkillByNumber(piSkill, pOVitals.GetSkillByNumber(piSkill) + At(piPinnacle, piTo) - At(piPinnacle, piFrom));
        }

        // Into the character's record, which the save is written from. The games never change an attribute themselves: the
        // second's save takes neither attributes nor skills from the vitals, and neither game's takes the load one can carry.
        private static void fKeep(UWPlayerVitals pOVitals, int piStrengthGained)
        {
            UWGameSession lOSession = UWGameSession.Current;

            if (lOSession == null)
                return;

            UWPlayerFile lOSecond = lOSession.PlayerState.Record.FileUw2;
            UWPlayerFile lOFile = lOSecond ?? lOSession.PlayerState.Record.FileUw1;

            if (lOFile == null)
                return;

            lOFile.Record[UWPlayerRecordLayout.Strength] = (byte)pOVitals.Strength;
            lOFile.Record[UWPlayerRecordLayout.Strength + 1] = (byte)pOVitals.Dexterity;
            lOFile.Record[UWPlayerRecordLayout.Strength + 2] = (byte)pOVitals.Intelligence;

            if (lOSecond != null)
                UWPlayerRecordUw2.WriteSkills(lOSecond, pOVitals.GetSkillByNumber);

            int liPerStrength = lOSecond != null ? UWPlayerRecordUw2.WeightPerStrength : UWRules.Current.Inventory.CarryPerStrength;

            UWBinary.Write16(lOFile.Record, UWPlayerRecordLayout.MaxWeight,
                UWPlayerRecord.MaxWeight(lOFile) + (piStrengthGained * liPerStrength));
        }
    }
}
