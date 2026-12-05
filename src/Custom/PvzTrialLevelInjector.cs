using Godot;
using Godot.Collections;

namespace PvzCustom;

/// <summary>
/// 把「每日试炼」章节注入到关卡选择界面的章节列表里。
/// 只改 <see cref="LevelChoose"/> 自己的 currentChapterList，不动
/// ResourceManager.LEVELS，因此不影响多人模式同步和通关进度统计。
/// 章节与关卡图标复用挑战模式已有的 uid，不引入任何新美术资源。
/// </summary>
public static class PvzTrialLevelInjector
{
	/// <summary>章节条目标记键，Select() 用它识别试炼章节。</summary>
	public const string ChapterFlagKey = "PvzTrial";

	private const string CatalogKey = "Challenge";

	private const string ChapterName = "每日试炼";

	private const string ChapterUnlockImage = "uid://bshcwntp2e2qp";

	private const string ChapterBackground = "uid://bk00lqvvwr3bt";

	private const string ChapterBuilding = "uid://btx8mrftr7l8x";

	private static readonly string[] LevelIcons =
	{
		"uid://dulje5hxpcwr0",
		"uid://dxh1af8b0drsg",
		"uid://dnvthf4tlyh4k"
	};

	public static void Inject(Array chapterList, string catalogKey)
	{
		if (chapterList == null || catalogKey != CatalogKey || ContainsTrialChapter(chapterList))
		{
			return;
		}

		int seed = PvzTrialLevelGenerator.TodaySeed();
		Array levels = new Array();
		for (int tier = 0; tier < PvzTrialLevelGenerator.TierCount; tier++)
		{
			levels.Add(new Dictionary
			{
				["OpenKey"] = "",
				["SaveKey"] = "",
				["UnlockImage"] = LevelIcons[tier % LevelIcons.Length],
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
			["Name"] = ChapterName,
			["OpenKey"] = "",
			["UnlockImage"] = ChapterUnlockImage,
			["LockImage"] = "",
			["Background"] = ChapterBackground,
			["Building"] = ChapterBuilding,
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
