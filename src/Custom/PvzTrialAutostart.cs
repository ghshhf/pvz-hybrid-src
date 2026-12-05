using System;
using Godot;

namespace PvzCustom;

/// <summary>
/// 无头自动化入口：命令行带 --pvz-trial[=seed/tier] 时，启动后直接进一局
/// 代码生成的试炼关卡，用于验证「改代码 -> 编译 -> 生效」闭环。
/// 再加 --pvz-trial-report=秒数 会在跑满秒数后打印波次状态并退出。
/// </summary>
public static class PvzTrialAutostart
{
	private const string TrialPrefix = "--pvz-trial=";

	private const string ReportPrefix = "--pvz-trial-report=";

	private const string CatalogFlag = "--pvz-trial-catalog";

	private static bool _started;

	public static void TryStart()
	{
		if (_started)
		{
			return;
		}
		string trialArg = null;
		double reportSeconds = 0.0;
		bool catalogCheck = false;
		foreach (string arg in OS.GetCmdlineArgs())
		{
			if (arg == null)
			{
				continue;
			}
			if (arg.StartsWith(TrialPrefix, StringComparison.Ordinal))
			{
				trialArg = arg.Substring(TrialPrefix.Length);
			}
			else if (arg.StartsWith(ReportPrefix, StringComparison.Ordinal)
				&& double.TryParse(arg.Substring(ReportPrefix.Length), out double parsed))
			{
				reportSeconds = parsed;
			}
			else if (arg == "--pvz-trial")
			{
				trialArg = "";
			}
			else if (arg == CatalogFlag)
			{
				catalogCheck = true;
			}
		}
		if (catalogCheck)
		{
			_started = true;
			RunCatalogCheck();
			return;
		}
		if (trialArg == null)
		{
			return;
		}
		_started = true;

		int seed = PvzTrialLevelGenerator.TodaySeed();
		int tier = 1;
		string[] parts = trialArg.Split('/');
		if (parts.Length == 2)
		{
			if (int.TryParse(parts[0], out int parsedSeed))
			{
				seed = parsedSeed;
			}
			if (int.TryParse(parts[1], out int parsedTier))
			{
				tier = parsedTier;
			}
		}
		Run(seed, tier, reportSeconds);
	}

	private static async void RunCatalogCheck()
	{
		SceneTree tree = Engine.GetMainLoop() as SceneTree;
		if (tree == null)
		{
			return;
		}
		ResourceManager.Instance.RequireFullGameplayResourcesReady("PvzTrialCatalogCheck");
		Global.Instance.currentLevelChoose = "Challenge";
		Global.Instance.currentChapterId = -1;
		Global.Instance.currentLevelId = -1;
		SceneManager.Instance.ChangeScene("LevelChoose");
		await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
		SceneTreeTimer timer = tree.CreateTimer(6.0);
		await timer.ToSignal(timer, SceneTreeTimer.SignalName.Timeout);

		LevelChoose choose = tree.CurrentScene as LevelChoose;
		if (choose == null)
		{
			GD.Print("[PvzTrial] catalog: LevelChoose scene not current");
			tree.Quit();
			return;
		}
		GD.Print($"[PvzTrial] catalog chapters={choose.currentChapterList.Count} menuChildren={choose.chapterMenu.GetChildCount()}");
		foreach (Variant entry in choose.currentChapterList)
		{
			if (entry.VariantType != Variant.Type.Dictionary)
			{
				continue;
			}
			Godot.Collections.Dictionary chapter = entry.AsGodotDictionary();
			GD.Print($"[PvzTrial] chapter name={chapter.GetValueOrDefault("Name", "")} "
				+ $"trial={PvzTrialLevelInjector.IsTrialChapter(chapter)} "
				+ $"levels={(chapter.GetValueOrDefault("Level", new Godot.Collections.Array()).AsGodotArray()).Count}");
		}
		tree.Quit();
	}

	/// <summary>
	/// 打印生成器写进关卡数据的词缀（数据层验证，不依赖玩家操作）。
	/// </summary>
	private static void ReportGeneratedAffixes(TowerDefenseLevelConfig config)
	{
		int zombieAffixed = 0;
		int zombieSpawns = 0;
		if (config.waveManager?.wave != null)
		{
			foreach (TowerDefenseLevelWaveConfig wave in config.waveManager.wave)
			{
				if (wave?.spawn == null)
				{
					continue;
				}
				foreach (TowerDefenseLevelSpawnConfig spawn in wave.spawn)
				{
					if (spawn == null)
					{
						continue;
					}
					zombieSpawns++;
					if (GodotObject.IsInstanceValid(spawn.overrideVal))
					{
						zombieAffixed++;
					}
				}
			}
		}

		int plantAffixed = 0;
		int plantCards = 0;
		foreach (Variant entry in config.packetBankList)
		{
			TowerDefenseLevelPacketConfig packet = entry.As<TowerDefenseLevelPacketConfig>();
			if (packet == null)
			{
				continue;
			}
			plantCards++;
			if (GodotObject.IsInstanceValid(packet.overrideVal))
			{
				plantAffixed++;
				string cost = packet.overrideVal.cost != -1 ? packet.overrideVal.cost.ToString() : "-";
				string cooldown = packet.overrideVal.packetCooldown != -1.0 ? packet.overrideVal.packetCooldown.ToString("0.##") : "-";
				GD.Print($"[PvzTrial] card {packet.packetName} cost={cost} cooldown={cooldown} "
					+ $"scale={packet.overrideVal.characterOverride?.scale} hp={packet.overrideVal.characterOverride?.hitpointScale}");
			}
		}
		GD.Print($"[PvzTrial] generated zombieSpawns={zombieSpawns} affixed={zombieAffixed} "
			+ $"plantCards={plantCards} affixed={plantAffixed}");
	}

	private static void ReportAffixes(SceneTree tree)
	{
		TowerDefenseManager manager = TowerDefenseManager.Instance;
		if (!GodotObject.IsInstanceValid(manager) || !GodotObject.IsInstanceValid(manager.characterRegistry))
		{
			GD.Print("[PvzTrial] affix report: registry not present");
			return;
		}
		System.Collections.Generic.List<TowerDefenseCharacter> characters = manager.characterRegistry.GetActiveCharacters();
		int tagged = 0;
		int total = 0;
		System.Collections.Generic.Dictionary<string, int> counts = new();
		if (characters != null)
		{
			foreach (TowerDefenseCharacter character in characters)
			{
				if (!GodotObject.IsInstanceValid(character) || character.isDestroy)
				{
					continue;
				}
				total++;
				if (!character.HasMeta(PvzTrialLevelGenerator.AffixMetaKey))
				{
					continue;
				}
				string name = character.GetMeta(PvzTrialLevelGenerator.AffixMetaKey, "").AsString();
				if (string.IsNullOrEmpty(name))
				{
					continue;
				}
				tagged++;
				counts.TryGetValue(name, out int existing);
				counts[name] = existing + 1;
			}
		}
		GD.Print($"[PvzTrial] affix report characters={total} tagged={tagged} layer={GodotObject.IsInstanceValid(PvzTrialAffixTagLayer.Current)}");
		foreach (System.Collections.Generic.KeyValuePair<string, int> pair in counts)
		{
			GD.Print($"[PvzTrial] affix {pair.Key} x{pair.Value}");
		}
	}

	private static async void Run(int seed, int tier, double reportSeconds)
	{
		SceneTree tree = Engine.GetMainLoop() as SceneTree;
		ResourceManager.Instance.RequireFullGameplayResourcesReady("PvzTrialAutostart");
		TowerDefenseLevelConfig config = PvzTrialLevelGenerator.CreateConfig(seed, tier);
		TowerDefenseManager.Instance.currentLevelConfig = config;
		Global.Instance.currentLevelId = 0;
		Global.Instance.enterLevelMode = "LoadLevel";
		Global.Instance.isEditor = false;
		GD.Print($"[PvzTrial] autostart seed={seed} tier={tier} map={config.map} "
			+ $"waves={config.waveManager?.wave?.Count ?? 0} sun={config.sunManager?.begin} "
			+ $"bank={config.packetBankMethod}");
		ReportGeneratedAffixes(config);
		SceneManager.Instance.ChangeScene("TowerDefense");
		// 标签层在场景切换后挂载；Ensure 内部用 CallDeferred，等 CurrentScene 就位。
		PvzTrialAffixTagLayer.Ensure();

		if (reportSeconds <= 0.0 || tree == null)
		{
			return;
		}
		await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
		SceneTreeTimer timer = tree.CreateTimer(reportSeconds);
		await timer.ToSignal(timer, SceneTreeTimer.SignalName.Timeout);
		TowerDefenseBattleFeatureWave wave = TowerDefenseBattleFeatureWave.Instance;
		if (GodotObject.IsInstanceValid(wave))
		{
			GD.Print($"[PvzTrial] report wave={wave.currentWave} final={wave.waveFinal} running={wave.isRunning}");
		}
		else
		{
			GD.Print("[PvzTrial] report: wave feature not present");
		}
		ReportAffixes(tree);
		tree.Quit();
	}
}
