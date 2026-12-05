#!/usr/bin/env python3
"""Byte-level patch of src/Misc/Level/LevelChoose.cs for the daily-trial levels.

Edit/Write tools rewrite the whole file and normalize line endings, which turns
a two-line change into a 1300-line diff. This script replaces exact byte
sequences instead and aborts unless every anchor occurs exactly once.
"""
import sys

PATH = "src/Misc/Level/LevelChoose.cs"

PATCHES = [
    # 1. inject the trial chapter into the local chapter list
    (
        "\t\t\tcurrentChapterList = (Godot.Collections.Array)ResourceManager.Instance.LEVELS[Global.Instance.currentLevelChoose][\"Chapter\"];\r\n",
        "\t\t\tcurrentChapterList = (Godot.Collections.Array)ResourceManager.Instance.LEVELS[Global.Instance.currentLevelChoose][\"Chapter\"];\r\n"
        "\t\t\tPvzCustom.PvzTrialLevelInjector.Inject(currentChapterList, Global.Instance.currentLevelChoose);\r\n",
    ),
    # 2. route trial levels through the generator instead of GD.Load
    (
        "\t\t\tstring text = GameSaveManager.Instance.GetKeyValue(\"CurrentDifficult\").AsString();\r\n"
        "\t\t\tchapterMenu.Set(\"alive\", true);\r\n"
        "\t\t\tGameSaveManager.Instance.SetKeyValue($\"AdventureChapter{currentChapterIndex + 1}Index\", id);\r\n"
        "\t\t\tGameSaveManager.Instance.Save();\r\n"
        "\t\t\tDictionary dictionary = (Dictionary)((Godot.Collections.Array)currentChapter[\"Level\"])[id];\r\n"
        "\t\t\tDictionary dictionary2 = (Dictionary)dictionary[\"Level\"];\r\n"
        "\t\t\tif (dictionary2[text].AsString() != \"\")\r\n"
        "\t\t\t{\r\n"
        "\t\t\t\tTowerDefenseManager.Instance.currentLevelConfig = GD.Load<TowerDefenseLevelConfig>(dictionary2[text].AsString());\r\n"
        "\t\t\t}\r\n"
        "\t\t\telse\r\n"
        "\t\t\t{\r\n"
        "\t\t\t\tTowerDefenseManager.Instance.currentLevelConfig = GD.Load<TowerDefenseLevelConfig>(dictionary2[\"Normal\"].AsString());\r\n"
        "\t\t\t}\r\n"
        "\t\t\tGlobal.Instance.currentLevelId = id;\r\n"
        "\t\t\tGlobal.Instance.enterLevelMode = \"LevelChoose\";\r\n"
        "\t\t\tif (Global.Instance.isMultiplayerMode && MultiPlayerManager.Instance.isHost)\r\n"
        "\t\t\t{\r\n"
        "\t\t\t\tMultiPlayerManager.Instance.SendSelectLevel(dictionary[\"SaveKey\"].AsString());\r\n"
        "\t\t\t\tawait MultiPlayerManager.Instance.StartCompatibleGameAsync();\r\n"
        "\t\t\t}\r\n"
        "\t\t\telse\r\n"
        "\t\t\t{\r\n"
        "\t\t\t\tSceneManager.Instance.ChangeScene(\"TowerDefense\");\r\n"
        "\t\t\t}\r\n"
        "\t\t\tbreak;\r\n",
        "\t\t\tstring text = GameSaveManager.Instance.GetKeyValue(\"CurrentDifficult\").AsString();\r\n"
        "\t\t\tchapterMenu.Set(\"alive\", true);\r\n"
        "\t\t\tDictionary dictionary = (Dictionary)((Godot.Collections.Array)currentChapter[\"Level\"])[id];\r\n"
        "\t\t\tDictionary dictionary2 = (Dictionary)dictionary[\"Level\"];\r\n"
        "\t\t\tstring levelPath = ((dictionary2[text].AsString() != \"\") ? dictionary2[text].AsString() : dictionary2[\"Normal\"].AsString());\r\n"
        "\t\t\tif (PvzCustom.PvzTrialLevelInjector.IsTrialChapter(currentChapter))\r\n"
        "\t\t\t{\r\n"
        "\t\t\t\t// 每日试炼：关卡由代码生成，不读 pck 资源、不写章节存档、不走多人同步。\r\n"
        "\t\t\t\tif (!PvzCustom.PvzTrialLevelGenerator.TryParsePath(levelPath, out var trialSeed, out var trialTier))\r\n"
        "\t\t\t\t{\r\n"
        "\t\t\t\t\tGD.PushError(\"[PvzTrial] 无法解析试炼关卡路径: \" + levelPath);\r\n"
        "\t\t\t\t\tbreak;\r\n"
        "\t\t\t\t}\r\n"
        "\t\t\t\tTowerDefenseManager.Instance.currentLevelConfig = PvzCustom.PvzTrialLevelGenerator.CreateConfig(trialSeed, trialTier);\r\n"
        "\t\t\t\tGlobal.Instance.currentLevelId = id;\r\n"
        "\t\t\t\tGlobal.Instance.enterLevelMode = \"LoadLevel\";\r\n"
        "\t\t\t\tGlobal.Instance.isEditor = false;\r\n"
        "\t\t\t\tGD.Print($\"[PvzTrial] seed={trialSeed} tier={trialTier} map={TowerDefenseManager.Instance.currentLevelConfig.map}\");\r\n"
        "\t\t\t\tSceneManager.Instance.ChangeScene(\"TowerDefense\");\r\n"
        "\t\t\t\tbreak;\r\n"
        "\t\t\t}\r\n"
        "\t\t\tGameSaveManager.Instance.SetKeyValue($\"AdventureChapter{currentChapterIndex + 1}Index\", id);\r\n"
        "\t\t\tGameSaveManager.Instance.Save();\r\n"
        "\t\t\tTowerDefenseManager.Instance.currentLevelConfig = GD.Load<TowerDefenseLevelConfig>(levelPath);\r\n"
        "\t\t\tGlobal.Instance.currentLevelId = id;\r\n"
        "\t\t\tGlobal.Instance.enterLevelMode = \"LevelChoose\";\r\n"
        "\t\t\tif (Global.Instance.isMultiplayerMode && MultiPlayerManager.Instance.isHost)\r\n"
        "\t\t\t{\r\n"
        "\t\t\t\tMultiPlayerManager.Instance.SendSelectLevel(dictionary[\"SaveKey\"].AsString());\r\n"
        "\t\t\t\tawait MultiPlayerManager.Instance.StartCompatibleGameAsync();\r\n"
        "\t\t\t}\r\n"
        "\t\t\telse\r\n"
        "\t\t\t{\r\n"
        "\t\t\t\tSceneManager.Instance.ChangeScene(\"TowerDefense\");\r\n"
        "\t\t\t}\r\n"
        "\t\t\tbreak;\r\n",
    ),
]


def main():
    with open(PATH, "rb") as fh:
        data = fh.read()
    for old, new in PATCHES:
        count = data.count(old.encode("utf-8"))
        if count != 1:
            print("anchor found %d times, aborting:\n%s" % (count, old[:200]))
            return 1
        data = data.replace(old.encode("utf-8"), new.encode("utf-8"), 1)
    with open(PATH, "wb") as fh:
        fh.write(data)
    print("patched %s" % PATH)
    return 0


if __name__ == "__main__":
    sys.exit(main())
