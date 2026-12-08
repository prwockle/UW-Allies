using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // Heal Other, as DFU Allies' co-op spell: a healing spell cast with the runes (In Mani, Mani, Vas Mani - not a potion's
    // or a wand's) while the other player stands right in front - within two squares, inside the view's middle - heals
    // them instead of the caster. The game rolls the heal as ever (UWSpellCasting, UWCoopHooks.HealGoesToOther and
    // HealOther); it is sent over, and the other player's game heals them. Not to a player who is down: that takes a
    // revival.
    public sealed class CoopHealOther
    {
        private const float ReachSquares = 2f;

        // Half the cone in front, in degrees.
        private const float HalfCone = 35f;

        private CoopSession mOSession;

        // For the log and the tests.
        public int Given { get; private set; }

        public int Taken { get; private set; }

        public string LastTaken { get; private set; } = string.Empty;

        public void Attach(CoopSession pOSession)
        {
            mOSession = pOSession;
            UWCoopHooks.HealGoesToOther = fGoesToOther;
            UWCoopHooks.HealOther = fSend;
        }

        public static void Detach()
        {
            UWCoopHooks.HealGoesToOther = null;
            UWCoopHooks.HealOther = null;
        }

        // Whether the other player stands right in front, up and on this level.
        public static bool InFront(CoopSession pOSession)
        {
            if (pOSession == null || !pOSession.HelloOk || !pOSession.SameGame || !pOSession.PartnerInWorld || !pOSession.InGame || pOSession.Loader == null
                || pOSession.Remote.Level != pOSession.Loader.CurrentLevelIndex || pOSession.Remote.Downed || pOSession.Remote.HitPoints <= 0)
                return false;

            Camera lOCamera = Camera.main;

            if (lOCamera == null)
                return false;

            Vector3 lOFeet = pOSession.LocalFeet;
            Vector2 lOTo = new Vector2(pOSession.Remote.X - lOFeet.x, pOSession.Remote.Z - lOFeet.z);
            float lfSquares = lOTo.magnitude / UWWorldScale.TileSize;

            if (lfSquares > ReachSquares)
                return false;

            // Standing on the same spot counts as in front.
            if (lOTo.sqrMagnitude < 1f)
                return true;

            Vector3 lOForward = lOCamera.transform.forward;
            Vector2 lOFacing = new Vector2(lOForward.x, lOForward.z);

            if (lOFacing.sqrMagnitude < 0.0001f)
                return false;

            return Vector2.Angle(lOFacing, lOTo) <= HalfCone;
        }

        private bool fGoesToOther()
        {
            return InFront(mOSession);
        }

        private void fSend(int piAmount, bool pbFull)
        {
            CoopSession lOSession = mOSession;

            if (lOSession == null || !lOSession.Net.Send(CoopProtocol.EncodeHeal(piAmount, pbFull)))
                return;

            Given++;
            CoopGame.Say("You heal " + lOSession.PeerName + (pbFull ? " fully." : "."));
            Debug.Log("[Coop] heal: healed " + lOSession.PeerName + " " + (pbFull ? "fully" : "by " + piAmount));
        }

        // The other player's heal came: the game's own healing, as their spell would have done for them.
        public void OnMessage(CoopSession pOSession, int piAmount, bool pbFull)
        {
            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (lOVitals == null || pOSession.Down.IsDown)
            {
                Debug.Log("[Coop] heal: " + pOSession.PeerName + "'s heal came, but there is no one up to heal here");

                return;
            }

            int liBefore = lOVitals.CurrentHP;

            if (pbFull)
                lOVitals.HealFully();
            else
                lOVitals.Heal(piAmount);

            Taken++;
            LastTaken = (pbFull ? "fully" : "by " + piAmount) + ", hit points " + liBefore + " -> " + lOVitals.CurrentHP + " of " + lOVitals.MaxHP;
            CoopGame.Say(pOSession.PeerName + " heals you.");
            Debug.Log("[Coop] heal: " + pOSession.PeerName + " healed this player " + LastTaken);
        }
    }
}
