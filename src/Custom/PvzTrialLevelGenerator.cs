using System;
using Godot;
using Godot.Collections;
using Array = Godot.Collections.Array;

namespace PvzCustom;

/// <summary>
/// 每日试炼：完全由代码生成的关卡。
/// 关卡数据与 pck 内的关卡 JSON 同构，构造后走游戏自己的
/// <see cref="TowerDefenseLevelConfig.Init"/> 解析，因此不需要任何新美术/场景资源。
/// 同一种子 + 同一难度档必然生成同一关卡（纯函数），便于复现和调参。
/// 数值、名称、池子全部来自 <see cref="PvzTrialConfig"/> 的外置 JSON，本类不写死任何内容。
/// </summary>
public static class PvzTrialLevelGenerator
{
	/// <summary>关卡条目里用来替代 res:// 路径的伪路径前缀。</summary>
	public const string PathPrefix = "pvztrial://";

	/// <summary>词缀名写进角色 metadata 的键，标签层据此显示。</summary>
	public const string AffixMetaKey = "pvz_affix";

	public static int TierCount => PvzTrialConfig.TierCount;

	public static int TodaySeed()
	{
		DateTime now = DateTime.Now;
		return now.Year * 10000 + now.Month * 100 + now.Day;
	}

	public static bool IsTrialPath(string path)
	{
		return !string.IsNullOrEmpty(path) && path.StartsWith(PathPrefix, StringComparison.Ordinal);
	}

	/// <summary>从伪路径解析出 (seed, tier)，格式 pvztrial://{seed}/{tier}。</summary>
	public static bool TryParsePath(string path, out int seed, out int tier)
	{
		seed = 0;
		tier = 0;
		if (!IsTrialPath(path))
		{
			return false;
		}
		string[] parts = path.Substring(PathPrefix.Length).Split('/');
		if (parts.Length != 2)
		{
			return false;
		}
		return int.TryParse(parts[0], out seed) && int.TryParse(parts[1], out tier);
	}

	public static string BuildPath(int seed, int tier)
	{
		return $"{PathPrefix}{seed}/{Math.Clamp(tier, 0, Math.Max(0, TierCount - 1))}";
	}

	public static TowerDefenseLevelConfig CreateConfig(int seed, int tier)
	{
		Dictionary levelData = BuildLevelData(seed, tier);
		Json json = new Json
		{
			Data = levelData
		};
		TowerDefenseLevelConfig config = new TowerDefenseLevelConfig
		{
			data = json
		};
		config.Init();
		// 与 CommandManager.TryLoadJsonLevel 保持一致：深拷贝一份，避免和
		// Json 实例共享可变状态。
		TowerDefenseLevelConfig copy = config.DuplicateDeep(Resource.DeepDuplicateMode.Internal) as TowerDefenseLevelConfig;
		return copy ?? config;
	}

	public static Dictionary BuildLevelData(int seed, int tier)
	{
		if (!PvzTrialConfig.TryLoad() || PvzTrialConfig.TierCount == 0)
		{
			return new Dictionary();
		}
		int tierIndex = Math.Clamp(tier, 0, PvzTrialConfig.TierCount - 1);
		PvzTrialTier cfg = PvzTrialConfig.Tiers[tierIndex];
		Random rng = new Random(unchecked(seed * 31 + tierIndex));

		string map = PvzTrialConfig.Maps[rng.Next(PvzTrialConfig.Maps.Length)];
		int dynamicSlots = ReadDynamicSlotCount();

		Array waves = new Array();
		for (int i = 0; i < cfg.WaveCount; i++)
		{
			double progress = cfg.WaveCount > 1 ? (double)i / (cfg.WaveCount - 1) : 0.0;
			double budget = cfg.BaseBudget + i * cfg.BudgetGrowth;
			int slots = progress < PvzTrialConfig.EarlyProgress ? cfg.SlotsEarly : cfg.SlotsLate;
			if (slots < 1)
			{
				slots = 1;
			}
			double slotBudget = budget / slots;

			Array spawns = new Array();
			for (int slot = 0; slot < slots; slot++)
			{
				ZombieWeight[] pool = PickPool(progress, slot);
				int cost = PickCost(progress, slot);
				string zombie = WeightedPick(pool, rng);
				int num = Math.Max(1, (int)Math.Floor(slotBudget / cost));
				Dictionary spawn = new Dictionary
				{
					["Line"] = -1,
					["Num"] = num,
					["Zombie"] = zombie
				};
				// 词缀按概率挂在整组 spawn 上，组内每只僵尸都带同一条。
				TryAttachZombieAffix(spawn, cfg, tierIndex, rng);
				spawns.Add(spawn);
			}

			bool flagWave = cfg.FlagInterval > 0 && (i + 1) % cfg.FlagInterval == 0;
			if (flagWave)
			{
				spawns.Add(new Dictionary
				{
					["Line"] = -1,
					["Num"] = 1,
					["Zombie"] = ReadFlagZombie()
				});
			}

			// 收尾几波至少有一只重型僵尸。
			if (cfg.FinalHeavyWaves > 0 && i >= cfg.WaveCount - cfg.FinalHeavyWaves)
			{
				Dictionary heavy = new Dictionary
				{
					["Line"] = -1,
					["Num"] = 1,
					["Zombie"] = WeightedPick(PvzTrialConfig.LateZombies, rng)
				};
				TryAttachZombieAffix(heavy, cfg, tierIndex, rng);
				spawns.Add(heavy);
			}

			Array plantfood = new Array();
			for (int s = 0; s < dynamicSlots; s++)
			{
				plantfood.Add(0);
			}

			waves.Add(new Dictionary
			{
				["Event"] = new Array(),
				["DynamicPlantfood"] = plantfood,
				["Spawn"] = spawns
			});
		}

		Array dynamic = new Array();
		for (int s = 0; s < dynamicSlots; s++)
		{
			dynamic.Add(new Dictionary());
		}

		Dictionary packetBank = BuildPacketBank(cfg, tierIndex, rng);

		Dictionary level = CopyDict(PvzTrialConfig.LevelDefaults);
		level["Name"] = $"Trial{seed}_{tierIndex}";
		level["Description"] = $"{PvzTrialConfig.ChapterName} {seed} · {cfg.Name}";
		level["LevelName"] = $"{PvzTrialConfig.ChapterName} · {cfg.Name}";
		level["LevelNumber"] = tierIndex + 1;
		level["Map"] = map;
		level["PacketBank"] = packetBank;
		level["SunManager"] = BuildSunManager(cfg);
		level["WaveManager"] = BuildWaveManager(cfg, waves, dynamic);
		return level;
	}

	private static Dictionary BuildPacketBank(PvzTrialTier cfg, int tierIndex, Random rng)
	{
		if (!cfg.UsePresetDeck || PvzTrialConfig.Decks.Length == 0)
		{
			return new Dictionary
			{
				["Method"] = "Choose",
				["Type"] = ReadChooseBankType(),
				["Value"] = new Array()
			};
		}

		string[] deck = PvzTrialConfig.Decks[rng.Next(PvzTrialConfig.Decks.Length)];
		Array deckValue = new Array();
		foreach (string packet in deck)
		{
			Dictionary entry = new Dictionary { ["PacketName"] = packet };
			TryAttachPlantAffix(entry, cfg, tierIndex, rng);
			deckValue.Add(entry);
		}
		return new Dictionary
		{
			["Method"] = "Preset",
			["Value"] = deckValue
		};
	}

	/// <summary>
	/// 给一组僵尸挂词缀。词缀数据原样写进 Spawn[].Override，由游戏自己的
	/// TowerDefenseCharacterOverride.ExecuteCharacter 应用。
	/// </summary>
	private static void TryAttachZombieAffix(Dictionary spawn, PvzTrialTier cfg, int tierIndex, Random rng)
	{
		if (cfg.ZombieAffixChance <= 0.0 || PvzTrialConfig.ZombieAffixes.Length == 0)
		{
			return;
		}
		if (rng.NextDouble() >= cfg.ZombieAffixChance)
		{
			return;
		}
		PvzTrialAffix? affix = PickAffix(PvzTrialConfig.ZombieAffixes, tierIndex, rng);
		if (affix == null)
		{
			return;
		}
		PvzTrialAffix value = affix.Value;
		Dictionary overrideData = CopyDict(value.CharacterOverride);
		AppendAffixTag(overrideData, value.Name);
		spawn["Override"] = overrideData;
	}

	/// <summary>
	/// 给一张植物卡挂词缀。角色侧走 Override.CharacterOverride，
	/// 费用/冷却等走 Override 顶层字段，都是 PacketBank 原生支持的键。
	/// </summary>
	private static void TryAttachPlantAffix(Dictionary packetEntry, PvzTrialTier cfg, int tierIndex, Random rng)
	{
		if (cfg.PlantAffixChance <= 0.0 || PvzTrialConfig.PlantAffixes.Length == 0)
		{
			return;
		}
		if (rng.NextDouble() >= cfg.PlantAffixChance)
		{
			return;
		}
		PvzTrialAffix? affix = PickAffix(PvzTrialConfig.PlantAffixes, tierIndex, rng);
		if (affix == null)
		{
			return;
		}
		PvzTrialAffix value = affix.Value;
		Dictionary overrideData = CopyDict(value.PacketOverride);
		Dictionary characterOverride = CopyDict(value.CharacterOverride);
		AppendAffixTag(characterOverride, value.Name);
		overrideData["CharacterOverride"] = characterOverride;
		ApplyRelativeScales(overrideData, packetEntry.GetValueOrDefault("PacketName", "").AsString(), value);
		packetEntry["Override"] = overrideData;
	}

	/// <summary>
	/// 把词缀的相对倍率换算成游戏 Override 需要的绝对值。
	/// 拿不到卡牌配置时跳过该字段——宁可词缀只生效角色侧，也不写错费用。
	/// </summary>
	private static void ApplyRelativeScales(Dictionary overrideData, string packetName, PvzTrialAffix affix)
	{
		if (affix.CostScale <= 0.0 && affix.CooldownScale <= 0.0)
		{
			return;
		}
		TowerDefensePacketConfig packet = TowerDefenseManager.GetPacketConfig(packetName);
		if (!GodotObject.IsInstanceValid(packet) || !GodotObject.IsInstanceValid(packet.characterConfig))
		{
			return;
		}
		if (affix.CostScale > 0.0)
		{
			overrideData["Cost"] = Math.Max(0, (int)Math.Round(packet.characterConfig.cost * affix.CostScale));
		}
		if (affix.CooldownScale > 0.0)
		{
			overrideData["PacketCooldown"] = Math.Max(0.0, packet.characterConfig.packetCooldown * affix.CooldownScale);
		}
	}

	/// <summary>
	/// 把词缀名塞进 PropertyChange，属性名用 Godot 内置的 metadata/ 前缀，
	/// 于是 character.Set() 会写成角色 metadata，不需要改任何游戏代码。
	/// </summary>
	private static void AppendAffixTag(Dictionary overrideData, string affixName)
	{
		Array propertyChange = overrideData.ContainsKey("PropertyChange")
			? overrideData["PropertyChange"].AsGodotArray()
			: new Array();
		propertyChange.Add(new Dictionary
		{
			["PropertyName"] = "metadata/" + AffixMetaKey,
			["Value"] = affixName
		});
		overrideData["PropertyChange"] = propertyChange;
	}

	private static PvzTrialAffix? PickAffix(PvzTrialAffix[] pool, int tierIndex, Random rng)
	{
		int total = 0;
		foreach (PvzTrialAffix entry in pool)
		{
			if (entry.MinTier <= tierIndex)
			{
				total += entry.Weight;
			}
		}
		if (total <= 0)
		{
			return null;
		}
		int roll = rng.Next(total);
		foreach (PvzTrialAffix entry in pool)
		{
			if (entry.MinTier > tierIndex)
			{
				continue;
			}
			roll -= entry.Weight;
			if (roll < 0)
			{
				return entry;
			}
		}
		return null;
	}

	/// <summary>Godot 的 Dictionary 没有复制构造，这里手写浅拷贝。</summary>
	private static Dictionary CopyDict(Dictionary source)
	{
		Dictionary copy = new Dictionary();
		if (source != null)
		{
			foreach (System.Collections.Generic.KeyValuePair<Variant, Variant> pair in source)
			{
				copy[pair.Key] = pair.Value;
			}
		}
		return copy;
	}

	private static Dictionary BuildSunManager(PvzTrialTier cfg)
	{
		Dictionary defaults = PvzTrialConfig.LevelDefaults.GetValueOrDefault("SunManager", new Dictionary()).AsGodotDictionary();
		Dictionary sun = CopyDict(defaults);
		sun["Begin"] = cfg.BeginSun;
		return sun;
	}

	private static Dictionary BuildWaveManager(PvzTrialTier cfg, Array waves, Array dynamic)
	{
		Dictionary defaults = PvzTrialConfig.LevelDefaults.GetValueOrDefault("WaveManager", new Dictionary()).AsGodotDictionary();
		Dictionary waveManager = CopyDict(defaults);
		waveManager["FlagWaveInterval"] = cfg.FlagInterval;
		waveManager["Dynamic"] = dynamic;
		waveManager["Wave"] = waves;
		return waveManager;
	}

	private static int ReadDynamicSlotCount()
	{
		Dictionary defaults = PvzTrialConfig.LevelDefaults.GetValueOrDefault("WaveManager", new Dictionary()).AsGodotDictionary();
		int count = defaults.GetValueOrDefault("DynamicSlotCount", 0).AsInt32();
		return count > 0 ? count : 1;
	}

	private static string ReadFlagZombie()
	{
		Dictionary defaults = PvzTrialConfig.LevelDefaults.GetValueOrDefault("WaveManager", new Dictionary()).AsGodotDictionary();
		return defaults.GetValueOrDefault("FlagZombie", "").AsString();
	}

	private static string ReadChooseBankType()
	{
		return PvzTrialConfig.LevelDefaults.GetValueOrDefault("choosePacketBankType", "").AsString();
	}

	private static ZombieWeight[] PickPool(double progress, int slot)
	{
		if (progress < PvzTrialConfig.EarlyProgress)
		{
			return PvzTrialConfig.EarlyZombies;
		}
		if (progress < PvzTrialConfig.LateProgress)
		{
			return slot == 0 ? PvzTrialConfig.MidZombies : PvzTrialConfig.EarlyZombies;
		}
		return slot switch
		{
			0 => PvzTrialConfig.LateZombies,
			1 => PvzTrialConfig.MidZombies,
			_ => PvzTrialConfig.EarlyZombies
		};
	}

	private static int PickCost(double progress, int slot)
	{
		if (progress < PvzTrialConfig.EarlyProgress)
		{
			return PvzTrialConfig.EarlyCost;
		}
		if (progress < PvzTrialConfig.LateProgress)
		{
			return slot == 0 ? PvzTrialConfig.MidCost : PvzTrialConfig.EarlyCost;
		}
		return slot switch
		{
			0 => PvzTrialConfig.LateCost,
			1 => PvzTrialConfig.MidCost,
			_ => PvzTrialConfig.EarlyCost
		};
	}

	private static string WeightedPick(ZombieWeight[] pool, Random rng)
	{
		int total = 0;
		foreach (ZombieWeight entry in pool)
		{
			total += entry.Weight;
		}
		int roll = rng.Next(total);
		foreach (ZombieWeight entry in pool)
		{
			roll -= entry.Weight;
			if (roll < 0)
			{
				return entry.Key;
			}
		}
		return pool[pool.Length - 1].Key;
	}
}
