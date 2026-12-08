using System;
using System.Globalization;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // The host's co-op rules, as DFU Allies' CO-OP RULES dials: how much damage the players' blows do to creatures and how
    // much damage the players take (-coop-damage-dealt, -coop-damage-taken; x1.00 is the original). The host sends them
    // after every greeting and the client plays by them. A player's blow is scaled where the game routes every blow
    // (UWBlowRouting.Land; a client's blow is scaled before it goes to the host), damage to a player in the game's damage
    // pipeline after the armour and the halving (UWDamagePipeline). A hit the dial would round away still does 1. And the
    // Permadeath choice RESPAWN (-coop-respawn): a downed player nobody revives wakes again (CoopDowned).
    public sealed class CoopRules
    {
        public int DealtPercent { get; private set; } = 100;

        public int TakenPercent { get; private set; } = 100;

        public bool Respawn { get; private set; }

        // For the log and the tests: blows and hits a dial changed.
        public int Changed { get; private set; }

        public void Install(CoopSession pOSession)
        {
            if (pOSession.IsHost)
            {
                DealtPercent = pOSession.Options.DamageDealtPercent;
                TakenPercent = pOSession.Options.DamageTakenPercent;
                Respawn = pOSession.Options.Respawn;

                if (DealtPercent != 100 || TakenPercent != 100 || Respawn)
                    Debug.Log("[Coop] rules: " + Describe());
            }

            UWCoopHooks.ScaleDamageDealt = piAmount => fScale(piAmount, DealtPercent);
            UWCoopHooks.ScaleDamageTaken = piAmount => fScale(piAmount, TakenPercent);
        }

        public static void Uninstall()
        {
            UWCoopHooks.ScaleDamageDealt = null;
            UWCoopHooks.ScaleDamageTaken = null;
        }

        // Host: after a greeting.
        public void SendTo(CoopSession pOSession)
        {
            if (pOSession.IsHost)
                pOSession.Net.Send(CoopProtocol.EncodeRules(DealtPercent, TakenPercent, Respawn));
        }

        // Client: the host's rules.
        public void OnMessage(CoopSession pOSession, int piDealtPercent, int piTakenPercent, bool pbRespawn)
        {
            if (pOSession.IsHost)
                return;

            bool lbNew = piDealtPercent != DealtPercent || piTakenPercent != TakenPercent || pbRespawn != Respawn;

            DealtPercent = Mathf.Clamp(piDealtPercent, 10, 1000);
            TakenPercent = Mathf.Clamp(piTakenPercent, 10, 1000);
            Respawn = pbRespawn;
            Debug.Log("[Coop] rules: " + pOSession.PeerName + "'s rules, " + Describe());

            if (lbNew)
                pOSession.Tell("* " + pOSession.PeerName + "'s rules: " + Describe() + ".");
        }

        public string Describe()
        {
            return "damage dealt x" + fFactor(DealtPercent) + ", damage taken x" + fFactor(TakenPercent) + (Respawn ? ", the downed wake again" : string.Empty);
        }

        private int fScale(int piAmount, int piPercent)
        {
            if (piPercent == 100 || piAmount <= 0)
                return piAmount;

            Changed++;

            return Math.Max(1, (int)Math.Round(piAmount * piPercent / 100.0, MidpointRounding.AwayFromZero));
        }

        private static string fFactor(int piPercent)
        {
            return (piPercent / 100f).ToString("0.00", CultureInfo.InvariantCulture);
        }
    }
}
