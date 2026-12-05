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
/// </summary>
public static class PvzTrialLevelGenerator
{
	/// <summary>关卡条目里用来替代 res:// 路径的伪路径前缀。</summary>
	public const string PathPrefix = "pvztrial://";

	public const int TierCount = 3;

	public static readonly string[] TierNames = { "简单", "普通", "困难" };

	private const int EarlyCost = 1;

	private const int MidCost = 2;

	private const int LateCost = 4;

	private const int DynamicSlotCount = 7;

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
		return $"{PathPrefix}{seed}/{Math.Clamp(tier, 0, TierCount - 1)}";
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
		int tierIndex = Math.Clamp(tier, 0, TierCount - 1);
		Random rng = new Random(unchecked(seed * 31 + tierIndex));

		int waveCount = tierIndex switch
		{
			0 => 10,
			1 => 16,
			_ => 22
		};
		double baseBudget = tierIndex switch
		{
			0 => 2.0,
			1 => 3.0,
			_ => 4.0
		};
		double budgetGrowth = tierIndex switch
		{
			0 => 0.5,
			1 => 0.8,
			_ => 1.1
		};
		int flagInterval = tierIndex switch
		{
			0 => 5,
			1 => 6,
			_ => 8
		};
		long beginSun = tierIndex switch
		{
			0 => 500L,
			1 => 300L,
			_ => 150L
		};
		string map = PvzTrialData.Maps[rng.Next(PvzTrialData.Maps.Length)];

		Array waves = new Array();
		for (int i = 0; i < waveCount; i++)
		{
			double progress = waveCount > 1 ? (double)i / (waveCount - 1) : 0.0;
			double budget = baseBudget + i * budgetGrowth;
			int slots = progress < 0.4 ? 2 : 3;
			double slotBudget = budget / slots;

			Array spawns = new Array();
			for (int slot = 0; slot < slots; slot++)
			{
				ZombieWeight[] pool = PickPool(progress, slot);
				int cost = PickCost(progress, slot);
				string zombie = WeightedPick(pool, rng);
				int num = Math.Max(1, (int)Math.Floor(slotBudget / cost));
				spawns.Add(new Dictionary
				{
					["Line"] = -1,
					["Num"] = num,
					["Zombie"] = zombie
				});
			}

			bool flagWave = flagInterval > 0 && (i + 1) % flagInterval == 0;
			if (flagWave)
			{
				spawns.Add(new Dictionary
				{
					["Line"] = -1,
					["Num"] = 1,
					["Zombie"] = "ZombieFlag"
				});
			}

			// 收尾两波至少有一只重型僵尸，普通档以上才加，避免简单档劝退。
			if (i >= waveCount - 2 && tierIndex >= 1)
			{
				spawns.Add(new Dictionary
				{
					["Line"] = -1,
					["Num"] = 1,
					["Zombie"] = WeightedPick(PvzTrialData.LateZombies, rng)
				});
			}

			Array plantfood = new Array();
			for (int s = 0; s < DynamicSlotCount; s++)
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
		for (int s = 0; s < DynamicSlotCount; s++)
		{
			dynamic.Add(new Dictionary());
		}

		Dictionary packetBank;
		if (tierIndex >= 2)
		{
			string[] deck = PvzTrialData.Decks[rng.Next(PvzTrialData.Decks.Length)];
			Array deckValue = new Array();
			foreach (string packet in deck)
			{
				deckValue.Add(packet);
			}
			packetBank = new Dictionary
			{
				["Method"] = "Preset",
				["Value"] = deckValue
			};
		}
		else
		{
			packetBank = new Dictionary
			{
				["Method"] = "Choose",
				["Type"] = "GeneralPlant",
				["Value"] = new Array()
			};
		}

		return new Dictionary
		{
			["Name"] = $"Trial{seed}_{tierIndex}",
			["Description"] = $"每日试炼 {seed} · {TierNames[tierIndex]}",
			["LevelName"] = $"每日试炼 · {TierNames[tierIndex]}",
			["LevelNumber"] = tierIndex + 1,
			["NextLevel"] = "",
			["HomeWorld"] = "Morden",
			["Talk"] = "",
			["Tutorial"] = "",
			["Map"] = map,
			["BGM"] = "Frontlawn",
			["Reward"] = new Dictionary
			{
				["RewardType"] = "Coin",
				["RewardFirst"] = 2000
			},
			["Event"] = new Dictionary
			{
				["EventInit"] = new Array(),
				["EventReady"] = new Array(),
				["EventStart"] = new Array()
			},
			["PreSpawn"] = new Dictionary
			{
				["Packet"] = new Array()
			},
			["PacketBank"] = packetBank,
			["SunManager"] = new Dictionary
			{
				["Open"] = true,
				["Begin"] = beginSun,
				["SpawnInterval"] = 12,
				["SpawnNum"] = 50,
				["MovingMethod"] = "Land"
			},
			["WaveManager"] = new Dictionary
			{
				["BeginCol"] = 20,
				["SpawnColStart"] = 5,
				["SpawnColEnd"] = 20,
				["FlagZombie"] = "ZombieFlag",
				["FlagWaveInterval"] = flagInterval,
				["MaxNextWaveHealthPercentage"] = 0.3,
				["MinNextWaveHealthPercentage"] = 0.15,
				["Dynamic"] = dynamic,
				["Wave"] = waves
			}
		};
	}

	private static ZombieWeight[] PickPool(double progress, int slot)
	{
		if (progress < 0.4)
		{
			return PvzTrialData.EarlyZombies;
		}
		if (progress < 0.75)
		{
			return slot == 0 ? PvzTrialData.MidZombies : PvzTrialData.EarlyZombies;
		}
		return slot switch
		{
			0 => PvzTrialData.LateZombies,
			1 => PvzTrialData.MidZombies,
			_ => PvzTrialData.EarlyZombies
		};
	}

	private static int PickCost(double progress, int slot)
	{
		if (progress < 0.4)
		{
			return EarlyCost;
		}
		if (progress < 0.75)
		{
			return slot == 0 ? MidCost : EarlyCost;
		}
		return slot switch
		{
			0 => LateCost,
			1 => MidCost,
			_ => EarlyCost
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
