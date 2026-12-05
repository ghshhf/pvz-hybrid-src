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
		SceneManager.Instance.ChangeScene("TowerDefense");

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
		tree.Quit();
	}
}
