// The few names the game's engine-free PSX files mention that live in Unity or in UWCoop's other files.

namespace UnityEngine
{
    internal static class Debug
    {
        public static void Log(object pOMessage)
        {
            System.Console.WriteLine(fPlain(pOMessage));
        }

        public static void LogWarning(object pOMessage)
        {
            System.Console.WriteLine("warning: " + fPlain(pOMessage));
        }

        private static string fPlain(object pOMessage)
        {
            string lsText = pOMessage == null ? string.Empty : pOMessage.ToString();

            return lsText.StartsWith("[Coop] ", System.StringComparison.Ordinal) ? lsText.Substring(7) : lsText;
        }
    }
}

namespace UnderworldRevisited
{
    internal static class Placeholder
    {
    }
}

// The disc is named on the command line; there is no user folder to look in.
internal static class UWUserFolder
{
    public static string Combine(string psName)
    {
        return null;
    }
}

namespace UWCoop
{
    internal static class CoopLook
    {
        public const byte RaceMountainFolk = 1;
        public const byte RaceGoblin = 2;
        public const byte RaceTrilkhai = 3;
    }
}
