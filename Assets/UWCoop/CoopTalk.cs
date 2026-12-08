using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UWDataImport;
using UWDataImport.UWData;

namespace UWCoop
{
    // Conversations. Each machine runs its own player's conversations, with its own copy of the partner. When one ends
    // (UWCoopHooks.ConversationEnded, after the game wrote back and the trade put its things away) the other machine gets
    // what it changed: the conversation's memory (what the partner remembers having said and been promised), what it
    // wrote into the partner (attitude, goal, "talked to", hit points, home, ally) and what the partner carries after a
    // trade. Quest flags and variables the conversation set go with the world state (CoopState), sent just before.
    //
    // The creature is the host's (the host runs every brain): its partner takes the client's changes, is moved where the
    // script sent it (the second game's teleport_talker), and the second game's schedules then run on the host, as they
    // run after every conversation (free_converse). The host's own conversations reach the client the same way; the
    // partner's record reaches it with the creature feed anyway, so there only the memory and the things count.
    public sealed class CoopTalk
    {
        public int Sent { get; private set; }

        public int Applied { get; private set; }

        // The last conversation that ended here or there, and its partner's mobile index (0 for none).
        public int LastSlot { get; private set; } = -1;

        public int LastCreature { get; private set; }

        public void Install()
        {
            UWCoopHooks.ConversationEnded = fEnded;
        }

        public void Uninstall()
        {
            UWCoopHooks.ConversationEnded = null;
        }

        private void fEnded(UWConversationSession pOConversation)
        {
            CoopSession lOSession = CoopSession.Instance;
            UWLevelLoader lOLoader = lOSession != null ? lOSession.Loader : null;

            if (pOConversation == null || lOSession == null || !lOSession.HelloOk || !lOSession.PartnerInWorld || !lOSession.Join.InWorld
                || lOLoader == null || lOLoader.CurrentLevel == null || lOLoader.UWDataImporter == null)
                return;

            UWLevel lOLevel = lOLoader.CurrentLevel;
            int[] liWords = lOLoader.UWDataImporter.ConversationGlobals != null ? lOLoader.UWDataImporter.ConversationGlobals.GetWords(pOConversation.Slot) : null;
            CoopProtocol.Talked lOTalked = new CoopProtocol.Talked
            {
                Level = (byte)lOLoader.CurrentLevelIndex,
                Slot = (ushort)pOConversation.Slot
            };

            if (liWords != null)
            {
                lOTalked.Memory = new ushort[liWords.Length];

                for (int liAt = 0; liAt < liWords.Length; liAt++)
                    lOTalked.Memory[liAt] = (ushort)liWords[liAt];
            }

            UWNpc lONpc = pOConversation.Npc;
            int liIndex = lONpc != null ? lOLevel.Masterlist.IndexOf(lONpc) : -1;

            if (liIndex > 1 && liIndex < UWLevArkLayout.MobileCount)
            {
                lOTalked.Npc = (ushort)liIndex;
                lOTalked.Attitude = lONpc.NPCAttitude;
                lOTalked.Goal = lONpc.NPCGoal;
                lOTalked.GTarg = lONpc.NPCGTarg;
                lOTalked.HitPoints = lONpc.HitPoints;
                lOTalked.HomeX = (byte)lONpc.Quality;
                lOTalked.HomeY = (byte)lONpc.Owner;
                lOTalked.TalkedTo = lONpc.NPCTalkedTo;
                lOTalked.Ally = lONpc.NPCIsAlly;
                lOTalked.Hungry = lONpc.RawNpcBytes != null && lONpc.RawNpcBytes.Length > 17 && (lONpc.RawNpcBytes[17] & 0x80) != 0;
                lOTalked.LootSpawned = lONpc.NPCLootSpawned;
                lOTalked.Teleports = pOConversation.HasTalkerTeleport;
                lOTalked.TeleportX = (byte)pOConversation.TalkerTeleportX;
                lOTalked.TeleportY = (byte)pOConversation.TalkerTeleportY;

                if (lONpc.Contents != null)
                {
                    lOTalked.Contents = new List<byte[]>();

                    foreach (UWObject lOItem in lONpc.Contents)
                    {
                        if (lOItem != null)
                            lOTalked.Contents.Add(fEncode(lOItem));
                    }
                }
            }

            // The quests and variables the conversation set, before the message that makes the host's schedules run.
            lOSession.State.SendNow(lOSession, lOLoader);
            lOSession.Net.Send(CoopProtocol.EncodeTalked(lOTalked));
            Sent++;
            LastSlot = lOTalked.Slot;
            LastCreature = lOTalked.Npc;
            Debug.Log("[Coop] conversation " + pOConversation.Slot + " ended here" + (lOTalked.Npc != 0 ? " with creature " + lOTalked.Npc + ": " + fDescribe(lOTalked) : string.Empty)
                + ", sent to " + lOSession.PeerName);
        }

        // The other player's conversation ended.
        public void Apply(CoopSession pOSession, UWLevelLoader pOLoader, CoopProtocol.Talked pOTalked)
        {
            if (pOTalked == null || pOLoader == null || pOLoader.UWDataImporter == null || (!pOSession.IsHost && !pOSession.Join.InWorld))
                return;

            DataImport lOData = pOLoader.UWDataImporter;
            int[] liWords = lOData.ConversationGlobals != null ? lOData.ConversationGlobals.GetWords(pOTalked.Slot) : null;

            if (liWords != null && pOTalked.Memory != null)
            {
                for (int liAt = 0; liAt < liWords.Length && liAt < pOTalked.Memory.Length; liAt++)
                    liWords[liAt] = pOTalked.Memory[liAt];
            }

            Applied++;
            LastSlot = pOTalked.Slot;
            LastCreature = pOTalked.Npc;

            UWLevel lOLevel = pOLoader.CurrentLevel;
            UWNpc lONpc = pOTalked.Npc > 1 && pOTalked.Level == pOLoader.CurrentLevelIndex && lOLevel != null && pOTalked.Npc < lOLevel.Masterlist.Count
                ? lOLevel.Masterlist[pOTalked.Npc] as UWNpc : null;

            if (lONpc == null)
            {
                Debug.Log("[Coop] " + pOSession.PeerName + "'s conversation " + pOTalked.Slot + " ended: its memory taken"
                    + (pOTalked.Npc > 1 ? ", creature " + pOTalked.Npc + " not on this level" : string.Empty));

                return;
            }

            if (pOTalked.Contents != null)
                fSetContents(lOLevel, lONpc, pOTalked.Contents);

            lONpc.NPCLootSpawned |= pOTalked.LootSpawned;

            if (pOSession.IsHost)
                fTakeIntoPartner(pOLoader, lONpc, pOTalked);

            Debug.Log("[Coop] " + pOSession.PeerName + "'s conversation " + pOTalked.Slot + " with creature " + pOTalked.Npc + " ended: " + Describe(lONpc));

            // free_converse: the schedules brought up to date, sparing the partner (second game; only the host runs them).
            if (pOSession.IsHost && CoopGame.IsUw2)
                UWScheduleHostUw2.RunAll(lONpc);
        }

        // Host: what the client's conversation wrote into its copy of the partner, as UWConversationSession.fWriteBackGlobals
        // writes it; then the creature reads it in, and goes where the script sent it.
        private static void fTakeIntoPartner(UWLevelLoader pOLoader, UWNpc pONpc, CoopProtocol.Talked pOTalked)
        {
            pONpc.NPCTalkedTo = pOTalked.TalkedTo;

            if (pONpc.RawNpcBytes != null && pONpc.RawNpcBytes.Length > 17)
            {
                byte[] lyRaw = (byte[])pONpc.RawNpcBytes.Clone();

                lyRaw[17] = (byte)((lyRaw[17] & 0x7F) | (pOTalked.Hungry ? 0x80 : 0));
                pONpc.RawNpcBytes = lyRaw;
            }

            pONpc.HitPoints = pOTalked.HitPoints;
            pONpc.Quality = pOTalked.HomeX;
            pONpc.Owner = pOTalked.HomeY;
            pONpc.NPCAttitude = pOTalked.Attitude;
            pONpc.NPCIsAlly = pOTalked.Ally;

            if (pONpc.NPCGoal != pOTalked.Goal || pONpc.NPCGTarg != pOTalked.GTarg)
                new UWCritterRecord(pONpc).SetNewGoal(pOTalked.Goal & UWNpcRecordCodec.GoalMask, pOTalked.GTarg & UWNpcRecordCodec.GTargMask);

            UWCritter lOCritter = UWCritter.AtIndex(pOTalked.Npc);

            if (lOCritter != null)
                lOCritter.RefreshFromData();

            if (!pOTalked.Teleports || !CoopGame.IsUw2)
                return;

            UWObjectClassProperties lOProperties = pOLoader.UWDataImporter.ObjectClassProperties;
            bool lbFlier = lOProperties != null && lOProperties.TryGetCritter(pONpc.ID, out UWObjectClassProperties.Critter lORow) && lORow.IsFlier;
            UWWorld lOWorld = UWWorld.Of(pOLoader);
            bool lbMoved = lOWorld != null && UWConversationRulesUw2.TeleportCritter(lOWorld, pONpc, pOTalked.TeleportX, pOTalked.TeleportY, lbFlier);

            Debug.Log("[Coop] the talker's teleport to " + pOTalked.TeleportX + "/" + pOTalked.TeleportY + (lbMoved ? " done" : " found no room"));
        }

        // The partner's things as the other machine has them: what is already here stays (and keeps its number), what is
        // new is made, what went is freed.
        private static void fSetContents(UWLevel pOLevel, UWNpc pONpc, List<byte[]> pORecords)
        {
            pONpc.EnsureContentsLoaded(pOLevel.Masterlist);

            if (pONpc.Contents == null)
                return;

            List<UWObject> lOOld = new List<UWObject>(pONpc.Contents);
            List<UWObject> lONew = new List<UWObject>();

            foreach (byte[] lyRecord in pORecords)
            {
                int liAt = lOOld.FindIndex(pOItem => pOItem != null && fSame(fEncode(pOItem), lyRecord));

                if (liAt >= 0)
                {
                    lONew.Add(lOOld[liAt]);
                    lOOld.RemoveAt(liAt);

                    continue;
                }

                UWObject lOItem = new UWObject((ushort)UWObjectRecordCodec.ReadId(lyRecord, 0));

                UWObjectRecordCodec.Read(lyRecord, 0, lOItem);
                lOItem.Link = 0;
                lOItem.WasSpawned = true;
                lOItem.SlotIndex = pOLevel.TakeStaticSlot();
                lONew.Add(lOItem);
            }

            foreach (UWObject lOGone in lOOld)
            {
                if (lOGone != null && lOGone.SlotIndex > 0)
                    pOLevel.ReturnStaticSlot(lOGone.SlotIndex);
            }

            pONpc.Contents.Clear();
            pONpc.Contents.AddRange(lONew);
        }

        // A thing in the original's record without its chain: a count or an enchantment stays, a container's link to its
        // own contents does not (it would point into the wrong list on the other machine).
        private static byte[] fEncode(UWObject pOItem)
        {
            byte[] lyRecord = new byte[UWObjectRecordCodec.RecordSize];
            int liLast = pOItem.HasQuantity || pOItem.Quantity >= 512 ? pOItem.Quantity : 0;

            UWObjectRecordCodec.Write(lyRecord, 0, pOItem, pOItem.ID, 0, liLast);

            return lyRecord;
        }

        private static bool fSame(byte[] pyA, byte[] pyB)
        {
            if (pyA.Length != pyB.Length)
                return false;

            for (int liAt = 0; liAt < pyA.Length; liAt++)
            {
                if (pyA[liAt] != pyB[liAt])
                    return false;
            }

            return true;
        }

        private static string fDescribe(CoopProtocol.Talked pOTalked)
        {
            StringBuilder lOText = new StringBuilder();

            lOText.Append("talked to ").Append(pOTalked.TalkedTo).Append(", attitude ").Append(pOTalked.Attitude).Append(", goal ").Append(pOTalked.Goal)
                .Append(", things");

            if (pOTalked.Contents != null)
            {
                foreach (byte[] lyRecord in pOTalked.Contents)
                    lOText.Append(" 0x").Append(UWObjectRecordCodec.ReadId(lyRecord, 0).ToString("X2"));
            }

            return lOText.ToString();
        }

        public static string Describe(UWNpc pONpc)
        {
            StringBuilder lOText = new StringBuilder();

            lOText.Append("talked to ").Append(pONpc.NPCTalkedTo).Append(", attitude ").Append(pONpc.NPCAttitude).Append(", goal ").Append(pONpc.NPCGoal)
                .Append(", things");

            if (pONpc.Contents != null)
            {
                foreach (UWObject lOItem in pONpc.Contents)
                {
                    if (lOItem != null)
                        lOText.Append(" 0x").Append(lOItem.ID.ToString("X2"));
                }
            }

            return lOText.ToString();
        }
    }
}
