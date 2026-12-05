using System;
using System.Collections.Generic;
using Godot;

namespace PvzCustom;

/// <summary>
/// 头顶词缀标签：给带词缀的角色画一行文字。
/// 词缀名由生成器通过官方 Override 的 PropertyChange 写进角色 metadata
/// （属性名用 Godot 内置的 metadata/ 前缀），本层只负责读和画，
/// 不改任何游戏代码，也不新建渲染管线。
/// 文字布局复用游戏自带的 HealthTextLayoutCache，避免每帧重建 TextLine。
/// </summary>
public sealed class PvzTrialAffixTagLayer : Node2D
{
	private const string FontPath = "uid://coqskwlqtnypf";

	private const int FontSize = 16;

	private const float LineWidth = 160f;

	private const int OutlineSize = 5;

	/// <summary>标签相对角色脚底向上的偏移（像素）。</summary>
	private const float HeightOffset = 120f;

	private static PvzTrialAffixTagLayer _instance;

	/// <summary>当前标签层实例，诊断用。</summary>
	public static PvzTrialAffixTagLayer Current => _instance;

	private readonly Dictionary<string, TextLine> _lines = new Dictionary<string, TextLine>(StringComparer.Ordinal);

	private Font _font;

	private bool _redrawRequested;

	/// <summary>
	/// 把标签层挂进当前场景。调用方通常紧跟在 ChangeScene 之后，此时 CurrentScene
	/// 还是旧场景，直接挂会被下一次场景切换销毁，所以逐帧重试直到挂上。
	/// </summary>
	public static void Ensure()
	{
		SceneTree tree = Engine.GetMainLoop() as SceneTree;
		if (tree == null || GodotObject.IsInstanceValid(_instance))
		{
			return;
		}
		tree.ProcessFrame += AttachDeferred;
	}

	private static void AttachDeferred()
	{
		SceneTree tree = Engine.GetMainLoop() as SceneTree;
		if (tree == null)
		{
			return;
		}
		if (GodotObject.IsInstanceValid(_instance))
		{
			tree.ProcessFrame -= AttachDeferred;
			return;
		}
		Node scene = tree.CurrentScene;
		if (!GodotObject.IsInstanceValid(scene) || !scene.IsNodeReady())
		{
			return;
		}
		// 战斗场景里才有波次 Feature；挂在 Loading/LevelChoose 上会被下次切换销毁。
		if (!GodotObject.IsInstanceValid(TowerDefenseBattleFeatureWave.Instance))
		{
			return;
		}
		tree.ProcessFrame -= AttachDeferred;
		PvzTrialAffixTagLayer layer = new PvzTrialAffixTagLayer
		{
			Name = "PvzTrialAffixTagLayer"
		};
		_instance = layer;
		scene.AddChild(layer);
		GD.Print($"[PvzTrial] tag layer attached to {scene.Name} ({scene.GetClass()})");
	}

	public override void _Ready()
	{
		base.TopLevel = true;
		base.GlobalTransform = Transform2D.Identity;
		base.ZAsRelative = false;
		base.LightMask = 0;
		base.ZIndex = 100;
		_font = GD.Load<Font>(FontPath);
		SetProcess(enable: true);
	}

	public override void _ExitTree()
	{
		foreach (TextLine line in _lines.Values)
		{
			if (GodotObject.IsInstanceValid(line))
			{
				line.Dispose();
			}
		}
		_lines.Clear();
		if (_instance == this)
		{
			_instance = null;
		}
	}

	public override void _Process(double delta)
	{
		// 角色每帧都在动，这里每帧请求重画；无词缀角色时 _Draw 直接返回。
		if (!_redrawRequested)
		{
			_redrawRequested = true;
			QueueRedraw();
		}
	}

	public override void _Draw()
	{
		_redrawRequested = false;
		if (!GodotObject.IsInstanceValid(_font))
		{
			return;
		}
		TowerDefenseManager manager = TowerDefenseManager.Instance;
		if (!GodotObject.IsInstanceValid(manager) || !GodotObject.IsInstanceValid(manager.characterRegistry))
		{
			return;
		}
		List<TowerDefenseCharacter> characters = manager.characterRegistry.GetActiveCharacters();
		if (characters == null)
		{
			return;
		}
		Rid canvasItem = GetCanvasItem();
		foreach (TowerDefenseCharacter character in characters)
		{
			if (!GodotObject.IsInstanceValid(character) || character.isDestroy)
			{
				continue;
			}
			string affix = ReadAffixName(character);
			if (string.IsNullOrEmpty(affix))
			{
				continue;
			}
			TextLine line = GetOrCreateLine(affix);
			if (line == null)
			{
				continue;
			}
			Vector2 center = character.GetLogicalGlobalPosition();
			Vector2 topLeft = new Vector2(center.X - LineWidth * 0.5f, center.Y - HeightOffset);
			line.DrawOutline(canvasItem, topLeft, OutlineSize, Colors.Black);
			line.Draw(canvasItem, topLeft, TagColor(character));
		}
	}

	private static string ReadAffixName(TowerDefenseCharacter character)
	{
		if (!character.HasMeta(PvzTrialLevelGenerator.AffixMetaKey))
		{
			return null;
		}
		return character.GetMeta(PvzTrialLevelGenerator.AffixMetaKey, "").AsString();
	}

	/// <summary>僵尸与植物用不同颜色，便于一眼区分敌我词缀。</summary>
	private static Color TagColor(TowerDefenseCharacter character)
	{
		return character.camp == TowerDefenseEnum.CHARACTER_CAMP.ZOMBIE
			? new Color(1f, 0.45f, 0.4f)
			: new Color(0.5f, 1f, 0.55f);
	}

	private TextLine GetOrCreateLine(string text)
	{
		if (_lines.TryGetValue(text, out TextLine cached) && GodotObject.IsInstanceValid(cached))
		{
			return cached;
		}
		TextLine line = new TextLine
		{
			Width = LineWidth,
			Alignment = HorizontalAlignment.Center
		};
		line.AddString(text, _font, FontSize);
		_lines[text] = line;
		return line;
	}
}
