using System;
using Godot;
using Godot.Collections;

namespace PvzCustom;

/// <summary>
/// 试炼配置的读取与校验。所有可调内容（难度档参数、僵尸池、卡组、地图、
/// 章节图标、词缀表）都在一份外置 JSON 里，代码里不写任何具体数值或名称。
/// JSON 缺失或字段不合法时 <see cref="TryLoad"/> 返回 false，由调用方决定
/// 不注入试炼章节——不内置兜底默认值，避免"配置缺失却悄悄跑出一局默认关卡"。
/// </summary>
public static class PvzTrialConfig
{
	/// <summary>配置文件名，放在游戏 exe 同目录。</summary>
	public const string FileName = "pvz_trial.json";

	/// <summary>当前配置里的难度档数量，注入器据此生成关卡条目。</summary>
	public static int TierCount => Tiers.Length;

	public static string ChapterName { get; private set; } = "";

	public static string CatalogKey { get; private set; } = "";

	public static string ChapterUnlockImage { get; private set; } = "";

	public static string ChapterBackground { get; private set; } = "";

	public static string ChapterBuilding { get; private set; } = "";

	public static string[] LevelIcons { get; private set; } = System.Array.Empty<string>();

	public static string[] Maps { get; private set; } = System.Array.Empty<string>();

	public static string[][] Decks { get; private set; } = System.Array.Empty<string[]>();

	public static ZombieWeight[] EarlyZombies { get; private set; } = System.Array.Empty<ZombieWeight>();

	public static ZombieWeight[] MidZombies { get; private set; } = System.Array.Empty<ZombieWeight>();

	public static ZombieWeight[] LateZombies { get; private set; } = System.Array.Empty<ZombieWeight>();

	public static PvzTrialTier[] Tiers { get; private set; } = System.Array.Empty<PvzTrialTier>();

	public static PvzTrialAffix[] ZombieAffixes { get; private set; } = System.Array.Empty<PvzTrialAffix>();

	public static PvzTrialAffix[] PlantAffixes { get; private set; } = System.Array.Empty<PvzTrialAffix>();

	/// <summary>难度档之间共享的关卡字段（地图、BGM、奖励等）。</summary>
	public static Dictionary LevelDefaults { get; private set; } = new Dictionary();

	/// <summary>波次形状：进度阈值与三层僵尸的预算单价。</summary>
	public static Dictionary WaveShape { get; private set; } = new Dictionary();

	public static double EarlyProgress => WaveShape.GetValueOrDefault("earlyProgress", 0.4).AsDouble();

	public static double LateProgress => WaveShape.GetValueOrDefault("lateProgress", 0.75).AsDouble();

	public static int EarlyCost => Math.Max(1, WaveShape.GetValueOrDefault("earlyCost", 1).AsInt32());

	public static int MidCost => Math.Max(1, WaveShape.GetValueOrDefault("midCost", 2).AsInt32());

	public static int LateCost => Math.Max(1, WaveShape.GetValueOrDefault("lateCost", 4).AsInt32());

	public static bool IsLoaded { get; private set; }

	public static string LoadError { get; private set; } = "";

	/// <summary>配置文件绝对路径（exe 同目录）。</summary>
	public static string ResolvePath()
	{
		string exe = OS.GetExecutablePath();
		string dir = string.IsNullOrEmpty(exe) ? "" : exe.GetBaseDir();
		return string.IsNullOrEmpty(dir) ? FileName : dir.PathJoin(FileName);
	}

	public static bool TryLoad()
	{
		if (IsLoaded)
		{
			return true;
		}
		string path = ResolvePath();
		if (!FileAccess.FileExists(path))
		{
			return Fail($"配置文件不存在: {path}");
		}
		using FileAccess file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
		if (file == null)
		{
			return Fail($"配置文件无法打开: {path}");
		}
		Variant parsed = Json.ParseString(file.GetAsText());
		if (parsed.VariantType != Variant.Type.Dictionary)
		{
			return Fail($"配置文件不是合法 JSON 对象: {path}");
		}
		Dictionary root = parsed.AsGodotDictionary();

		ChapterName = root.GetValueOrDefault("chapterName", "").AsString();
		CatalogKey = root.GetValueOrDefault("catalog", "").AsString();
		Dictionary chapter = root.GetValueOrDefault("chapter", new Dictionary()).AsGodotDictionary();
		ChapterUnlockImage = chapter.GetValueOrDefault("unlockImage", "").AsString();
		ChapterBackground = chapter.GetValueOrDefault("background", "").AsString();
		ChapterBuilding = chapter.GetValueOrDefault("building", "").AsString();
		LevelIcons = ReadStringArray(chapter.GetValueOrDefault("levelIcons", new Godot.Collections.Array()));

		Maps = ReadStringArray(root.GetValueOrDefault("maps", new Godot.Collections.Array()));
		Decks = ReadDecks(root.GetValueOrDefault("decks", new Godot.Collections.Array()));

		Dictionary pools = root.GetValueOrDefault("zombiePools", new Dictionary()).AsGodotDictionary();
		EarlyZombies = ReadWeights(pools.GetValueOrDefault("early", new Godot.Collections.Array()));
		MidZombies = ReadWeights(pools.GetValueOrDefault("mid", new Godot.Collections.Array()));
		LateZombies = ReadWeights(pools.GetValueOrDefault("late", new Godot.Collections.Array()));

		LevelDefaults = root.GetValueOrDefault("levelDefaults", new Dictionary()).AsGodotDictionary();
		WaveShape = root.GetValueOrDefault("waveShape", new Dictionary()).AsGodotDictionary();

		Tiers = ReadTiers(root.GetValueOrDefault("tiers", new Godot.Collections.Array()));
		ZombieAffixes = ReadAffixes(root.GetValueOrDefault("zombieAffixes", new Godot.Collections.Array()));
		PlantAffixes = ReadAffixes(root.GetValueOrDefault("plantAffixes", new Godot.Collections.Array()));

		if (string.IsNullOrEmpty(ChapterName))
		{
			return Fail("缺少 chapterName");
		}
		if (string.IsNullOrEmpty(CatalogKey))
		{
			return Fail("缺少 catalog");
		}
		if (LevelIcons.Length == 0)
		{
			return Fail("chapter.levelIcons 为空");
		}
		if (Maps.Length == 0)
		{
			return Fail("maps 为空");
		}
		if (EarlyZombies.Length == 0 || MidZombies.Length == 0 || LateZombies.Length == 0)
		{
			return Fail("zombiePools 的 early/mid/late 不能为空");
		}
		if (Tiers.Length == 0)
		{
			return Fail("tiers 为空");
		}
		if (WaveShape.Count == 0)
		{
			return Fail("waveShape 为空");
		}
		IsLoaded = true;
		LoadError = "";
		GD.Print($"[PvzTrial] 配置已加载: {path} tiers={Tiers.Length} maps={Maps.Length} "
			+ $"decks={Decks.Length} zombies={EarlyZombies.Length}/{MidZombies.Length}/{LateZombies.Length} "
			+ $"affixes=僵尸{ZombieAffixes.Length}/植物{PlantAffixes.Length}");
		return true;
	}

	private static bool Fail(string message)
	{
		LoadError = message;
		GD.PushError("[PvzTrial] 配置不可用: " + message);
		return false;
	}

	private static string[] ReadStringArray(Variant value)
	{
		if (value.VariantType != Variant.Type.Array)
		{
			return System.Array.Empty<string>();
		}
		Godot.Collections.Array array = value.AsGodotArray();
		string[] result = new string[array.Count];
		for (int i = 0; i < array.Count; i++)
		{
			result[i] = array[i].AsString();
		}
		return result;
	}

	private static string[][] ReadDecks(Variant value)
	{
		if (value.VariantType != Variant.Type.Array)
		{
			return System.Array.Empty<string[]>();
		}
		Godot.Collections.Array array = value.AsGodotArray();
		string[][] result = new string[array.Count][];
		for (int i = 0; i < array.Count; i++)
		{
			result[i] = ReadStringArray(array[i]);
		}
		return result;
	}

	private static ZombieWeight[] ReadWeights(Variant value)
	{
		if (value.VariantType != Variant.Type.Array)
		{
			return System.Array.Empty<ZombieWeight>();
		}
		Godot.Collections.Array array = value.AsGodotArray();
		System.Collections.Generic.List<ZombieWeight> result = new();
		foreach (Variant entry in array)
		{
			if (entry.VariantType != Variant.Type.Dictionary)
			{
				continue;
			}
			Dictionary dict = entry.AsGodotDictionary();
			string key = dict.GetValueOrDefault("key", "").AsString();
			int weight = dict.GetValueOrDefault("weight", 1).AsInt32();
			if (!string.IsNullOrEmpty(key) && weight > 0)
			{
				result.Add(new ZombieWeight(key, weight));
			}
		}
		return result.ToArray();
	}

	private static PvzTrialTier[] ReadTiers(Variant value)
	{
		if (value.VariantType != Variant.Type.Array)
		{
			return System.Array.Empty<PvzTrialTier>();
		}
		Godot.Collections.Array array = value.AsGodotArray();
		PvzTrialTier[] result = new PvzTrialTier[array.Count];
		for (int i = 0; i < array.Count; i++)
		{
			if (array[i].VariantType != Variant.Type.Dictionary)
			{
				continue;
			}
			Dictionary dict = array[i].AsGodotDictionary();
			result[i] = new PvzTrialTier(
				dict.GetValueOrDefault("name", $"档位{i}").AsString(),
				dict.GetValueOrDefault("waveCount", 10).AsInt32(),
				dict.GetValueOrDefault("baseBudget", 2.0).AsDouble(),
				dict.GetValueOrDefault("budgetGrowth", 0.5).AsDouble(),
				dict.GetValueOrDefault("flagInterval", 5).AsInt32(),
				dict.GetValueOrDefault("beginSun", 300L).AsInt64(),
				dict.GetValueOrDefault("slotsEarly", 2).AsInt32(),
				dict.GetValueOrDefault("slotsLate", 3).AsInt32(),
				dict.GetValueOrDefault("usePresetDeck", false).AsBool(),
				dict.GetValueOrDefault("finalHeavyWaves", 0).AsInt32(),
				dict.GetValueOrDefault("zombieAffixChance", 0.0).AsDouble(),
				dict.GetValueOrDefault("plantAffixChance", 0.0).AsDouble());
		}
		return result;
	}

	private static PvzTrialAffix[] ReadAffixes(Variant value)
	{
		if (value.VariantType != Variant.Type.Array)
		{
			return System.Array.Empty<PvzTrialAffix>();
		}
		Godot.Collections.Array array = value.AsGodotArray();
		System.Collections.Generic.List<PvzTrialAffix> result = new();
		foreach (Variant entry in array)
		{
			if (entry.VariantType != Variant.Type.Dictionary)
			{
				continue;
			}
			Dictionary dict = entry.AsGodotDictionary();
			string name = dict.GetValueOrDefault("name", "").AsString();
			if (string.IsNullOrEmpty(name))
			{
				continue;
			}
			int weight = dict.GetValueOrDefault("weight", 1).AsInt32();
			if (weight <= 0)
			{
				continue;
			}
			int minTier = dict.GetValueOrDefault("minTier", 0).AsInt32();
			Dictionary characterOverride = dict.GetValueOrDefault("override", new Dictionary()).AsGodotDictionary();
			Dictionary packetOverride = dict.GetValueOrDefault("packetOverride", new Dictionary()).AsGodotDictionary();
			// 相对倍率：生成器按真实卡牌数值换算成绝对值再写进 Override，
			// 因为游戏的 Cost / PacketCooldown 覆盖是绝对值而非倍率。
			double costScale = dict.GetValueOrDefault("costScale", 0.0).AsDouble();
			double cooldownScale = dict.GetValueOrDefault("cooldownScale", 0.0).AsDouble();
			result.Add(new PvzTrialAffix(name, weight, minTier, characterOverride, packetOverride, costScale, cooldownScale));
		}
		return result.ToArray();
	}
}

/// <summary>僵尸池条目：名称 + 抽取权重。</summary>
public readonly struct ZombieWeight
{
	public readonly string Key;
	public readonly int Weight;

	public ZombieWeight(string key, int weight)
	{
		Key = key;
		Weight = weight;
	}
}

/// <summary>一个难度档的全部可调参数。</summary>
public readonly struct PvzTrialTier
{
	public readonly string Name;
	public readonly int WaveCount;
	public readonly double BaseBudget;
	public readonly double BudgetGrowth;
	public readonly int FlagInterval;
	public readonly long BeginSun;
	public readonly int SlotsEarly;
	public readonly int SlotsLate;
	public readonly bool UsePresetDeck;
	public readonly int FinalHeavyWaves;
	public readonly double ZombieAffixChance;
	public readonly double PlantAffixChance;

	public PvzTrialTier(string name, int waveCount, double baseBudget, double budgetGrowth,
		int flagInterval, long beginSun, int slotsEarly, int slotsLate, bool usePresetDeck,
		int finalHeavyWaves, double zombieAffixChance, double plantAffixChance)
	{
		Name = name;
		WaveCount = waveCount;
		BaseBudget = baseBudget;
		BudgetGrowth = budgetGrowth;
		FlagInterval = flagInterval;
		BeginSun = beginSun;
		SlotsEarly = slotsEarly;
		SlotsLate = slotsLate;
		UsePresetDeck = usePresetDeck;
		FinalHeavyWaves = finalHeavyWaves;
		ZombieAffixChance = zombieAffixChance;
		PlantAffixChance = plantAffixChance;
	}
}

/// <summary>
/// 一条词缀。数据部分原样透传给游戏的官方 Override 通道，代码不解释其含义：
/// <see cref="CharacterOverride"/> 走 Spawn[].Override（僵尸）或
/// PacketBank.Value[].Override.CharacterOverride（植物）；
/// <see cref="PacketOverride"/> 走植物卡包的 Cost / CostMultiple / PacketCooldown 等。
/// </summary>
public readonly struct PvzTrialAffix
{
	public readonly string Name;
	public readonly int Weight;
	public readonly int MinTier;
	public readonly Dictionary CharacterOverride;
	public readonly Dictionary PacketOverride;
	public readonly double CostScale;
	public readonly double CooldownScale;

	public PvzTrialAffix(string name, int weight, int minTier, Dictionary characterOverride,
		Dictionary packetOverride, double costScale, double cooldownScale)
	{
		Name = name;
		Weight = weight;
		MinTier = minTier;
		CharacterOverride = characterOverride ?? new Dictionary();
		PacketOverride = packetOverride ?? new Dictionary();
		CostScale = costScale;
		CooldownScale = cooldownScale;
	}
}
