namespace UWDataImport.UWData
{
	/// <summary>
	/// ONE THING IN FLIGHT, THE CORE'S (cleanup plan 2, phase D step W5, 2026-12-02): its mobile record, which the motion
	/// core steps, and what its hits need - the damage before its dice and its type, the impact picture, who launched it,
	/// whether it was read from the level data, and its contact with the player. The picture that shows it is the host's
	/// (View); UWProjectileFlight carried all of this on the picture until then.
	/// </summary>
	public sealed class UWFlight
	{
		public UWFlight(UWMobileRecord pORecord, int piBaseDamage, int piDamageType, int piImpactId, object pOShooter,
			UWCreatureActor pOLauncher, bool pbFromLevelData)
		{
			Record = pORecord;
			BaseDamage = piBaseDamage;
			DamageType = piDamageType;
			ImpactId = piImpactId;
			Shooter = pOShooter;
			Launcher = pOLauncher;
			FromLevelData = pbFromLevelData;
		}

		/// <summary>The mobile record the motion core steps.</summary>
		public UWMobileRecord Record { get; }

		/// <summary>The missile's damage before its dice - the base the hit rolls (UWAttackResolution.Missile, missile_thwack
		/// -> do_damage) or UWAttackResolution.NoMissileDamage - and its type.</summary>
		public int BaseDamage { get; }

		public int DamageType { get; }

		/// <summary>What a hit or the detonation shows, or -1 (UWRunicMagic.GetProjectileImpactId).</summary>
		public int ImpactId { get; }

		/// <summary>The player's side that shot it (the host's missile host), null for a creature's and a trap's - kept for
		/// the host, which knows its type.</summary>
		public object Shooter { get; }

		/// <summary>The creature that launched it, or null for the player's and the traps'.</summary>
		public UWCreatureActor Launcher { get; }

		/// <summary>Read from the level data - a save, a level entered again: nothing of its launch is known but the record,
		/// so its hit takes the base, the type and the attacker from the record's item and owner byte (missile_newhit).</summary>
		public bool FromLevelData { get; }

		/// <summary>The player's own: the record's owner byte (last_hit) is his index - a trap's missile is nobody's.</summary>
		public bool PlayersOwn => Record != null && UWMissileHitRules.IsPlayersOwn(Record.Owner);

		/// <summary>The player touched it at the launch: that contact does not strike until he is out of reach.</summary>
		public bool TouchingPlayer { get; set; }

		/// <summary>The game clock (PIT ticks) of this missile's last hit on the player, -1 for none: a walk-in strikes again
		/// only after UWMissileHitRules.WalkInHitIntervalTicks.</summary>
		public long LastPlayerHitTick { get; set; } = -1;

		/// <summary>The host's picture of it, null for none.</summary>
		public object View { get; set; }

		/// <summary>Co-op: it struck a creature (UWMissileRecovery spares only a missile that hit nobody).</summary>
		public bool StruckCreature { get; set; }

		/// <summary>Co-op: a lying thing knocked into the air again, not a shot (UWMissileRecovery keeps those too).</summary>
		public bool KnockedLoose { get; set; }

		/// <summary>Co-op: how often a missile kept by UWMissileRecovery found no footing and was launched again.</summary>
		public int Relaunches { get; set; }

		public enum RecoveryEnum
		{
			Unrolled,
			Spared,
			Broken
		}

		/// <summary>Co-op: what UWMissileRecovery decided for this missile the first time it would have been lost (one roll
		/// per missile).</summary>
		public RecoveryEnum Recovery { get; set; }
	}
}
