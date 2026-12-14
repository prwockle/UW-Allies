using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // The scenarios of the single-player mods that ride in a pair run (-coop-inspect, -coop-shield, -coop-arrows): missile recovery,
    // the held shield, and the paperdoll inspection of the other player.
    public sealed partial class CoopTest
    {
        // ------------------------------------------------------------------ the other player's gear (CoopInspect)

        private int miInspectStep;
        private float mfInspectSince = -1f;
        private float mfInspectLoggedAt = -1f;

        // -coop-inspect: 5 s after both stand in one world each puts on gear (the host all of it with a shield, the client a cap and
        // boots), then the client asks to see the host's gear at 11 s and the host the client's at 14 s; each logs what it was shown
        // at 22 s and the shots follow (the open card).
        private void fInspectScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Inspect || miInspectStep >= 4)
                return;

            if (!mOSession.PartnerInWorld || !mOSession.Join.InWorld || !mOSession.HasRemote)
            {
                if (miInspectStep == 0)
                    mfInspectSince = -1f;

                return;
            }

            if (mfInspectSince < 0f)
                mfInspectSince = Time.unscaledTime;

            float lfSince = Time.unscaledTime - mfInspectSince;
            UWInventoryModel lOInventory = CoopGame.WeaponHand(out UWArmorItemMap.BodySlot leWeaponSlot);

            if (lOInventory == null)
                return;

            if (miInspectStep == 0 && lfSince > 5f)
            {
                miInspectStep = 1;
                fPutOn(pOLoader, lOInventory, 0x2C, UWArmorItemMap.BodySlot.Helmet);
                fPutOn(pOLoader, lOInventory, 0x29, UWArmorItemMap.BodySlot.Boots);

                if (mOSession.IsHost)
                {
                    fPutOn(pOLoader, lOInventory, 0x20, UWArmorItemMap.BodySlot.Chest);
                    fPutOn(pOLoader, lOInventory, 0x26, UWArmorItemMap.BodySlot.Gloves);
                    fPutOn(pOLoader, lOInventory, 0x23, UWArmorItemMap.BodySlot.Legs);
                    fPutOn(pOLoader, lOInventory, 0x05, leWeaponSlot);
                    fPutOn(pOLoader, lOInventory, 0x36, UWArmorItemMap.BodySlot.RightRing);
                    fPutOn(pOLoader, lOInventory, 0x3C, UWArmourProtection.GetShieldSlot(lOInventory.IsLeftHanded));
                }
            }
            else if (miInspectStep == 1 && lfSince > (mOSession.IsHost ? 14f : 11f))
            {
                miInspectStep = 2;
                Debug.Log("[Coop] scenario: inspect: asks to see the other player's gear -> " + mOSession.Inspect.Ask(mOSession));
            }
            else if (miInspectStep == 2 && lfSince > 22f)
            {
                miInspectStep = 3;
                mfInspectLoggedAt = Time.unscaledTime;
                Debug.Log("[Coop] scenario: inspect: shown " + mOSession.Inspect.Opened + ", answered " + mOSession.Inspect.Answered + ", the card is open "
                    + mOSession.Inspect.IsOpen + (mOSession.Inspect.Shown != null ? " with " + mOSession.Inspect.Shown.Lines.Count + " lines" : string.Empty));
            }
        }

        private bool InspectShotReady => miInspectStep >= 3 && Time.unscaledTime - mfInspectLoggedAt > 1f;

        // ------------------------------------------------------------------ the held shield (UWHeldShield)

        private int miShieldStep;
        private float mfShieldSince = -1f;
        private float mfShieldAt;

        // -coop-shield: 8 s in this player puts a longsword and a shield on; a shot "lowered" (the shield hangs at the side), then the
        // weapon is drawn and a shot "raised" 2 s later; the log says what was drawn.
        private void fShieldScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Shield || miShieldStep >= 4)
                return;

            if (mfShieldSince < 0f)
                mfShieldSince = Time.unscaledTime;

            float lfSince = Time.unscaledTime - mfShieldSince;
            UWInventoryModel lOInventory = CoopGame.WeaponHand(out UWArmorItemMap.BodySlot leWeaponSlot);

            if (lOInventory == null)
                return;

            if (miShieldStep == 0 && lfSince > 8f)
            {
                miShieldStep = 1;
                fPutOn(pOLoader, lOInventory, 0x05, leWeaponSlot);
                fPutOn(pOLoader, lOInventory, 0x3C, UWArmourProtection.GetShieldSlot(lOInventory.IsLeftHanded));
                mfShieldAt = Time.unscaledTime;
            }
            else if (miShieldStep == 1 && Time.unscaledTime - mfShieldAt > 2f)
            {
                miShieldStep = 2;
                Debug.Log("[Coop] scenario: shield: lowered, the weapon drawn " + CoopGame.WeaponDrawn + ", frames so far " + UWHeldShield.Frames);
                fNamedShot("lowered", true);
                mfShieldAt = Time.unscaledTime;
            }
            else if (miShieldStep == 2 && Time.unscaledTime - mfShieldAt > 1.5f)
            {
                miShieldStep = 3;
                fDrawWeapon();
                mfShieldAt = Time.unscaledTime;
            }
            else if (miShieldStep == 3 && Time.unscaledTime - mfShieldAt > 2f)
            {
                miShieldStep = 4;
                Debug.Log("[Coop] scenario: shield: raised, the weapon drawn " + CoopGame.WeaponDrawn + ", shield 0x"
                    + (UWHeldShield.WornShield(lOInventory.GetEquipped, lOInventory.IsLeftHanded)?.ID ?? 0).ToString("X2") + ", frames " + UWHeldShield.Frames);
            }
        }

        private bool ShieldShotReady => miShieldStep >= 4;

        // The fight command, as the weapon scenario gives it.
        private static void fDrawWeapon()
        {
            if (CoopGame.IsUw2)
            {
                PropertyInfo lOCommand = typeof(UWGameScreenUw2).GetProperty("Command", BindingFlags.Static | BindingFlags.Public);

                if (lOCommand != null && lOCommand.GetSetMethod(true) != null)
                    lOCommand.GetSetMethod(true).Invoke(null, new object[] { UWGameScreenUw2.CommandEnum.Fight });
            }
            else if (UWScene.Interaction != null)
            {
                UWScene.Interaction.IsCombatModeActive = true;
            }
        }

        // ------------------------------------------------------------------ missile recovery (UWMissileRecovery)

        private int miArrowsFired;
        private int[] miArrowsBefore;
        private float mfArrowsNext;
        private float mfArrowsSince = -1f;
        private bool mbArrowsLogged;

        // -coop-arrows: from 10 s in this player shoots 60 missiles round the compass, one every 0.2 s - sling stones, bolts and
        // arrows in turn, of a poor quality, so that the walls wear some out - and 8 s after the last logs how many of each lie
        // on the level more than before (the other player's too, by the world sync) and what the mod saved.
        private void fArrowScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Arrows || mbArrowsLogged)
                return;

            if (mfArrowsSince < 0f)
                mfArrowsSince = Time.unscaledTime;

            UWMissiles lOMissiles = UWMissiles.Ensure(pOLoader);

            if (lOMissiles == null)
                return;

            if (miArrowsBefore == null && Time.unscaledTime - mfArrowsSince > 9f)
                miArrowsBefore = fLyingMissiles(pOLoader);

            if (miArrowsFired < 60 && Time.unscaledTime - mfArrowsSince > 10f && Time.unscaledTime >= mfArrowsNext)
            {
                int liMissile = UWObjectMechanics.SlingStoneObjectId + miArrowsFired % 3;
                float lfAngle = miArrowsFired * (360f / 60f) * Mathf.Deg2Rad;
                Vector3 lODirection = new Vector3(Mathf.Sin(lfAngle), 0f, Mathf.Cos(lfAngle));
                int liSpeed = pOLoader.UWDataImporter.ObjectProperties.GetRangedSpeed(liMissile);

                UWMissiles.AimFromDirection(lODirection, liSpeed, out int liHeading, out int liPitch);

                IUWMissileHost lIShooter = CoopGame.IsUw2 ? (IUWMissileHost)UWAttackUw2.Current : UWScene.Interaction;

                lOMissiles.LaunchFromPlayer(null, liMissile, liHeading, liPitch, liSpeed, 1, UWDamageTypes.Missile, -1, lIShooter, 1);
                miArrowsFired++;
                mfArrowsNext = Time.unscaledTime + 0.2f;

                if (miArrowsFired == 60)
                    mfArrowsSince = Time.unscaledTime - 10f + 8f;
            }
            else if (miArrowsFired >= 60 && Time.unscaledTime - mfArrowsSince > 10f)
            {
                mbArrowsLogged = true;
                int[] liNow = fLyingMissiles(pOLoader);
                int liAirborne = Object.FindObjectsByType<UWProjectileFlight>(FindObjectsInactive.Exclude).Length;

                Debug.Log("[Coop] scenario: arrows: fired " + miArrowsFired + ", lying " + (liNow[0] - miArrowsBefore[0]) + " sling stones " + (liNow[1] - miArrowsBefore[1])
                    + " bolts " + (liNow[2] - miArrowsBefore[2]) + " arrows, impacts " + UWMissileRecovery.Impacts + ", worn out " + UWMissileRecovery.Destroying
                    + ", kept " + UWMissileRecovery.SparedAtImpact + " at an impact " + UWMissileRecovery.SparedAtLanding + " at a landing, lost " + UWMissileRecovery.Lost
                    + ", still in the air " + liAirborne + ", the mod is on " + UWMissileRecovery.Enabled);

                foreach (string lsLine in mOSession.World.Dump(pOLoader))
                    Debug.Log("[Dump] " + lsLine);
            }
        }

        private bool ArrowsShotReady => mbArrowsLogged;

        // How many sling stones, bolts and arrows lie on the level (a pile counts its number).
        private static int[] fLyingMissiles(UWLevelLoader pOLoader)
        {
            int[] liCount = new int[3];

            for (int liY = 0; liY < UWWorldScale.TilesPerAxis; liY++)
            {
                for (int liX = 0; liX < UWWorldScale.TilesPerAxis; liX++)
                {
                    UWTile lOTile = pOLoader.CurrentLevel.GetTile(liX, liY);

                    if (lOTile == null || lOTile.ObjectsInTile == null)
                        continue;

                    foreach (UWObject lOObject in lOTile.ObjectsInTile)
                    {
                        int liKind = lOObject != null ? lOObject.ID - UWObjectMechanics.SlingStoneObjectId : -1;

                        if (liKind >= 0 && liKind < 3)
                            liCount[liKind] += lOObject.HasQuantity && lOObject.Quantity > 0 && lOObject.Quantity < 512 ? lOObject.Quantity : 1;
                    }
                }
            }

            return liCount;
        }

        // ------------------------------------------------------------------ many like things put down at once (CoopWorld)

        private int miDropsPut;
        private float mfDropsSince = -1f;
        private bool mbDropsStarted;
        private int miDropsX;
        private int miDropsY;
        private bool mbDropsLogged;
        private bool mbDropsStruck;
        private UWObject mODropsDoor;
        private int miDropsDoorNumber = -1;
        private int miDropsDoorQuality;

        // -coop-drops: from 10 s in both players put 40 pieces of the same debris down on the client's starting square, one a
        // frame (as a volley of breaking arrows does); 25 s in each counts them there - all 80 must be on both (the square has
        // none at first). The client also strikes a door once (the wooden one with the lowest number) - it must be worn alike on
        // both.
        private void fDropsScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Drops || mbDropsLogged)
                return;

            if (mfDropsSince < 0f)
                mfDropsSince = Time.unscaledTime;

            float lfSince = Time.unscaledTime - mfDropsSince;
            int liKind = UWObjectDamageRules.FirstDebrisObjectId;

            if (!mbDropsStarted && lfSince > 9f)
            {
                Vector3 lOAt = UWScene.Player.transform.position;
                UWTilePos lOTile = UWTileQueries.WorldToTile(lOAt.x, lOAt.z);

                miDropsX = lOTile.X;
                miDropsY = lOTile.Y;
                mbDropsStarted = true;
                fPickDoor(pOLoader);
                Debug.Log("[Coop] scenario: drops: onto square (" + miDropsX + "," + miDropsY + ")");
            }
            else if (mbDropsStarted && miDropsPut < 40 && lfSince > 10f)
            {
                UWObject lOObject = new UWObject((ushort)liKind);

                if (pOLoader.UWDataImporter != null)
                    UWObjectAppearance.Apply(lOObject, pOLoader.UWDataImporter.Textures, pOLoader.CurrentLevel.TextureInfos);

                lOObject.XPos = 3;
                lOObject.YPos = 3;

                pOLoader.WorldEdit.Place(lOObject, miDropsX, miDropsY, lOObject.XPos, lOObject.YPos,
                    pOLoader.CurrentLevel.GetTile(miDropsX, miDropsY).FloorHeight >> 1, true, UWWorldEdit.Arrival.PutDown);
                miDropsPut++;
            }
            else if (!mbDropsStruck && !mOSession.IsHost && miDropsPut >= 40 && lfSince > 18f)
            {
                mbDropsStruck = true;

                if (mODropsDoor != null && pOLoader.TryGetEntity(mODropsDoor, out UWEntityInfo lOEntity) && lOEntity != null)
                {
                    UWDamageable lOBody = lOEntity.GetComponentInParent<UWDamageable>();

                    UWScene.World.Damage(UWWorld.TargetOf(lOBody), UWBlow.PlayerBlow(2 << lOBody.QualityClass));
                }
            }
            else if (miDropsPut >= 40 && lfSince > 25f)
            {
                mbDropsLogged = true;
                Debug.Log("[Coop] scenario: drops: done, put " + miDropsPut + ", square holds " + fCountKind(pOLoader, liKind) + ", door " + miDropsDoorNumber
                    + " worn " + (miDropsDoorQuality - fQualityAt(pOLoader, miDropsDoorNumber)));
            }
        }

        private void fPickDoor(UWLevelLoader pOLoader)
        {
            List<UWObject> lOMaster = pOLoader.CurrentLevel.Masterlist;

            for (int liAt = UWLevArkLayout.MobileCount; liAt < lOMaster.Count && mODropsDoor == null; liAt++)
            {
                UWObject lOObject = lOMaster[liAt];

                if (lOObject == null || lOObject.ID < 0x140 || lOObject.ID > 0x143 || !pOLoader.TryGetEntity(lOObject, out UWEntityInfo lOEntity) || lOEntity == null)
                    continue;

                UWDamageable lOBody = lOEntity.GetComponentInParent<UWDamageable>();

                if (lOBody == null)
                    continue;

                mODropsDoor = lOObject;
                miDropsDoorNumber = liAt;
                miDropsDoorQuality = lOObject.Quality;
                Debug.Log("[Coop] scenario: drops: door " + liAt + " (kind 0x" + lOObject.ID.ToString("X3") + ") at quality " + miDropsDoorQuality);
            }
        }

        private int fQualityAt(UWLevelLoader pOLoader, int piNumber)
        {
            List<UWObject> lOMaster = pOLoader.CurrentLevel.Masterlist;

            return piNumber >= 0 && piNumber < lOMaster.Count && lOMaster[piNumber] != null ? lOMaster[piNumber].Quality : miDropsDoorQuality;
        }

        private int fCountKind(UWLevelLoader pOLoader, int piKind)
        {
            UWTile lOTile = pOLoader.CurrentLevel.GetTile(miDropsX, miDropsY);
            int liCount = 0;

            foreach (UWObject lOObject in lOTile.ObjectsInTile)
            {
                if (lOObject != null && lOObject.ID == piKind)
                    liCount++;
            }

            return liCount;
        }

        private bool DropsShotReady => mbDropsLogged;

        // ------------------------------------------------------------------ ambient beds (UWAmbientBeds)

        private int miAmbientStep;
        private float mfAmbientSince = -1f;
        private float mfAmbientAt;
        private bool mbAmbientLevel;
        private bool mbAmbientZone;
        private bool mbAmbientBack;
        private bool mbAmbientWater;
        private string msAmbientFolder;

        private bool AmbientShotReady => miAmbientStep >= 8;

        // -coop-ambient: this player's folder gets four synthetic beds (a second of a tone each: the level's, a zone's, water's and
        // lava's) and an ambient.json; 8 s in the level's bed must be playing, then a zone laid round the player's square must
        // take over (the level's fading out), then a zone elsewhere must hand back to the level's; last, if the level has water, this
        // player steps beside it and the loop must sound. Everything it wrote it removes at the end.
        private void fAmbientScenario(UWLevelLoader pOLoader)
        {
            if (!mOOptions.Ambient || miAmbientStep >= 8)
                return;

            UWAmbientBedPlayer lOPlayer = UWAmbientBedPlayer.Instance;

            if (lOPlayer == null)
                return;

            if (mfAmbientSince < 0f)
                mfAmbientSince = Time.unscaledTime;

            float lfSince = Time.unscaledTime - mfAmbientSince;
            int liLevel = pOLoader.CurrentLevelIndex + 1;

            if (miAmbientStep == 0 && lfSince > 1f)
            {
                miAmbientStep = 1;
                msAmbientFolder = Path.Combine(Path.Combine(UWUserFolder.Combine("Ambient"), UWMods.GameId(UnderworldRevisited.UWSettings.Game)), string.Empty);
                Directory.CreateDirectory(msAmbientFolder);
                fTone(Path.Combine(msAmbientFolder, "level" + liLevel.ToString("00") + ".wav"), 220f);
                fTone(Path.Combine(msAmbientFolder, "zone.wav"), 330f);
                fTone(Path.Combine(msAmbientFolder, "water.wav"), 440f);
                fTone(Path.Combine(msAmbientFolder, "lava.wav"), 110f);
                File.WriteAllText(Path.Combine(msAmbientFolder, "ambient.json"), "{\"FadeSeconds\":0.5}");
                lOPlayer.Rescan();
                Debug.Log("[Coop] scenario: ambient: four beds written to " + msAmbientFolder);
            }
            else if (miAmbientStep == 1 && lfSince > 8f && (lOPlayer.IsPlaying("level" + liLevel.ToString("00") + ".wav", 0.99f) || lfSince > 20f))
            {
                miAmbientStep = 2;
                mbAmbientLevel = lOPlayer.IsPlaying("level" + liLevel.ToString("00") + ".wav", 0.99f);
                Debug.Log("[Coop] scenario: ambient: the level's bed " + mbAmbientLevel + " - " + lOPlayer.Describe());

                int liX = lOPlayer.TileX;
                int liY = lOPlayer.TileY;

                File.WriteAllText(Path.Combine(msAmbientFolder, "ambient.json"), "{\"FadeSeconds\":0.5,\"Zones\":[{\"Name\":\"here\",\"Level\":" + liLevel + ",\"X0\":" + (liX - 2)
                    + ",\"Y0\":" + (liY - 2) + ",\"X1\":" + (liX + 2) + ",\"Y1\":" + (liY + 2) + ",\"File\":\"zone.wav\"}]}");
                lOPlayer.Rescan();
                mfAmbientAt = Time.unscaledTime;
            }
            else if (miAmbientStep == 2 && Time.unscaledTime - mfAmbientAt > 8f)
            {
                miAmbientStep = 3;
                mbAmbientZone = lOPlayer.IsPlaying("zone.wav", 0.99f) && lOPlayer.IsSilent("level" + liLevel.ToString("00") + ".wav");
                Debug.Log("[Coop] scenario: ambient: the zone's bed took over " + mbAmbientZone + " - " + lOPlayer.Describe());
                File.WriteAllText(Path.Combine(msAmbientFolder, "ambient.json"), "{\"FadeSeconds\":0.5,\"Zones\":[{\"Name\":\"far\",\"Level\":" + liLevel
                    + ",\"X0\":0,\"Y0\":0,\"X1\":1,\"Y1\":1,\"File\":\"zone.wav\"}]}");
                lOPlayer.Rescan();
                mfAmbientAt = Time.unscaledTime;
            }
            else if (miAmbientStep == 3 && Time.unscaledTime - mfAmbientAt > 8f)
            {
                miAmbientStep = 4;
                mbAmbientBack = lOPlayer.IsPlaying("level" + liLevel.ToString("00") + ".wav", 0.99f) && lOPlayer.IsSilent("zone.wav");
                Debug.Log("[Coop] scenario: ambient: back to the level's bed " + mbAmbientBack + " - " + lOPlayer.Describe());

                // Water: a square beside it on this level, if there is one.
                UWLevel lOLevel = pOLoader.CurrentLevel;
                UWTilePos lOStand = default;
                bool lbFound = false;

                for (int liY = 0; liY < UWWorldScale.TilesPerAxis && !lbFound; liY++)
                {
                    for (int liX = 0; liX < UWWorldScale.TilesPerAxis && !lbFound; liX++)
                    {
                        UWTile lOTile = lOLevel.GetTile(liX, liY);

                        if (lOTile == null || lOTile.TileType == UWTile.TileTypeEnum.solid || !pOLoader.IsWaterTile(lOTile))
                            continue;

                        foreach (int[] lyStep in new[] { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 } })
                        {
                            UWTile lONear = lOLevel.GetTile(liX + lyStep[0], liY + lyStep[1]);

                            if (lONear != null && lONear.TileType == UWTile.TileTypeEnum.open && !pOLoader.IsWaterTile(lONear) && !pOLoader.IsLavaTile(lONear))
                            {
                                lOStand = new UWTilePos(liX + lyStep[0], liY + lyStep[1]);
                                lbFound = true;

                                break;
                            }
                        }
                    }
                }

                if (lbFound)
                {
                    pOLoader.TeleportTo(pOLoader.CurrentLevelIndex, lOStand.X, lOStand.Y);
                    mfAmbientAt = Time.unscaledTime;
                    Debug.Log("[Coop] scenario: ambient: stands beside water at " + lOStand.X + "/" + lOStand.Y);
                }
                else
                {
                    miAmbientStep = 6;
                    mfAmbientAt = Time.unscaledTime - 100f;
                    Debug.Log("[Coop] scenario: ambient: no water on this level to stand beside");
                }
            }
            else if (miAmbientStep == 4 && Time.unscaledTime - mfAmbientAt > 6f)
            {
                miAmbientStep = 6;
                mbAmbientWater = lOPlayer.IsPlaying("water.wav", 0.5f);
                Debug.Log("[Coop] scenario: ambient: the water loop " + mbAmbientWater + " - " + lOPlayer.Describe());
            }
            else if (miAmbientStep == 6)
            {
                miAmbientStep = 8;

                foreach (string lsFile in new[] { "ambient.json", "zone.wav", "water.wav", "lava.wav", "level" + liLevel.ToString("00") + ".wav" })
                    File.Delete(Path.Combine(msAmbientFolder, lsFile));

                lOPlayer.Rescan();
                Debug.Log("[Coop] scenario: ambient: done, level bed " + mbAmbientLevel + ", zone bed " + mbAmbientZone + ", level bed again " + mbAmbientBack
                    + ", water loop " + mbAmbientWater + ", started " + UWAmbientBeds.Started);
            }
        }

        // One second of a sine tone, 16 bit mono at 22050 Hz, as a WAV file.
        private static void fTone(string psPath, float pfHertz)
        {
            const int Rate = 22050;
            short[] lySamples = new short[Rate];

            for (int liAt = 0; liAt < lySamples.Length; liAt++)
                lySamples[liAt] = (short)(Mathf.Sin(2f * Mathf.PI * pfHertz * liAt / Rate) * 6000f);

            using (FileStream lOStream = new FileStream(psPath, FileMode.Create))
            using (BinaryWriter lOWriter = new BinaryWriter(lOStream))
            {
                lOWriter.Write(new[] { 'R', 'I', 'F', 'F' });
                lOWriter.Write(36 + (lySamples.Length * 2));
                lOWriter.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                lOWriter.Write(16);
                lOWriter.Write((short)1);
                lOWriter.Write((short)1);
                lOWriter.Write(Rate);
                lOWriter.Write(Rate * 2);
                lOWriter.Write((short)2);
                lOWriter.Write((short)16);
                lOWriter.Write(new[] { 'd', 'a', 't', 'a' });
                lOWriter.Write(lySamples.Length * 2);

                foreach (short lySample in lySamples)
                    lOWriter.Write(lySample);
            }
        }
    }
}
