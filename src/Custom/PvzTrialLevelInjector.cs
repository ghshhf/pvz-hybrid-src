using Godot;
using Godot.Collections;

namespace PvzCustom;

/// <summary>
/// 把试炼章节注入到关卡选择界面的章节列表里。
/// 只改 <see cref="LevelChoose"/> 自己的 currentChapterList，不动
/// ResourceManager.LEVELS，因此不影响多人模式同步和通关进度统计。
/// 章节名、目标目录、图标 uid 全部来自外置配置，不写死在这里。
/// 配置不可用时直接不注入——宁可没有试炼，也不冒出一局数值不明的关卡。
/// </summary>
public static class PvzTrialLevelInjector
{
	/// <summary>章节条目标记键，Select() 用它识别试炼章节。</summary>
	public const string ChapterFlagKey = "PvzTrial";

	public static void Inject(Array chapterList, string catalogKey)
	{
		if (chapterList == null || !PvzTrialConfig.TryLoad())
		{
			return;
		}
		if (catalogKey != PvzTrialConfig.CatalogKey || ContainsTrialChapter(chapterList))
		{
			return;
		}

		int seed = PvzTrialLevelGenerator.TodaySeed();
		Array levels = new Array();
		for (int tier = 0; tier < PvzTrialConfig.TierCount; tier++)
		{
			levels.Add(new Dictionary
			{
				["OpenKey"] = "",
				["SaveKey"] = "",
				["UnlockImage"] = PvzTrialConfig.LevelIcons[tier % PvzTrialConfig.LevelIcons.Length],
				["Level"] = new Dictionary
				{
					["Normal"] = PvzTrialLevelGenerator.BuildPath(seed, tier),
					["Difficult"] = "",
					["Ultimate"] = ""
				}
			});
		}

		chapterList.Add(new Dictionary
		{
			["Name"] = PvzTrialConfig.ChapterName,
			["OpenKey"] = "",
			["UnlockImage"] = PvzTrialConfig.ChapterUnlockImage,
			["LockImage"] = "",
			["Background"] = PvzTrialConfig.ChapterBackground,
			["Building"] = PvzTrialConfig.ChapterBuilding,
			[ChapterFlagKey] = true,
			["Level"] = levels
		});
	}

	public static bool IsTrialChapter(Dictionary chapter)
	{
		return chapter != null && chapter.GetValueOrDefault(ChapterFlagKey, false).AsBool();
	}

	private static bool ContainsTrialChapter(Array chapterList)
	{
		foreach (Variant entry in chapterList)
		{
			if (entry.VariantType == Variant.Type.Dictionary && IsTrialChapter(entry.AsGodotDictionary()))
			{
				return true;
			}
		}
		return false;
	}
}
