#!/usr/bin/env python3
"""Generate the trial config JSON (pvz_trial.json) from the extracted level JSONs.

Scans every level JSON under the extracted pck dump and derives:
  * zombie tiers (early / mid / late) from where each zombie appears in a level
  * a pool of real preset card banks (so generated levels use shippable decks)

Everything else in the output (chapter, tiers, waveShape, levelDefaults,
affixes) is hand-authored in tools/pvz_trial_base.json and copied through
verbatim, so tuning a number never requires a rebuild.

Usage:
  python tools/gen_trial_data.py <all_json_dir> <base_json> <out_json>

The dump is produced by gdre_tools / pck_get.py; it is NOT part of this repo.
Re-run only when the game version changes.
"""
import collections
import glob
import json
import os
import sys

# Zombies whose behaviour depends on terrain, on special spawn plumbing or on a
# level event to make sense. Excluded so generated levels stay playable on the
# plain front-yard maps with no extra event wiring.
EXCLUDE_SUBSTRINGS = (
    "Dolphin", "Dolphi", "Snorkle", "Duck", "Bungi", "Balloon", "Zamboni",
    "Digger", "Ladder", "Pogo", "Shadow", "Sleeper", "Angel", "Imppult",
    "Catapult", "Bobsled", "Yeti", "Mecha", "Zomboss", "Elite",
    "GargantuarArmed", "Portal", "Merchant", "Hypno", "Chess", "Vampire",
    "Ghost", "Aircraft", "Sea", "Shark", "Swan", "Jackbox", "Necromancer",
)

MAX_ZOMBIES_PER_TIER = 40
MAX_DECKS = 24


def load_levels(src):
    for path in glob.glob(os.path.join(src, "Asset__Config__Level__TowerDefense__*.json")):
        try:
            with open(path, encoding="utf-8-sig") as fh:
                data = json.load(fh)
        except Exception:
            continue
        if isinstance(data, dict) and "WaveManager" in data:
            yield data


def zombie_tiers(levels):
    rel_sum = collections.Counter()
    hits = collections.Counter()
    for lv in levels:
        waves = (lv.get("WaveManager") or {}).get("Wave") or []
        if len(waves) < 4:
            continue
        seen = set()
        for i, wave in enumerate(waves):
            rel = i / max(1, len(waves) - 1)
            for spawn in (wave.get("Spawn") or []):
                if not isinstance(spawn, dict):
                    continue
                name = spawn.get("Zombie")
                if not name or name in seen:
                    continue
                seen.add(name)
                rel_sum[name] += rel
                hits[name] += 1

    tiers = {"early": [], "mid": [], "late": []}
    scored = []
    for name, count in hits.items():
        if count < 3:
            continue
        if any(sub in name for sub in EXCLUDE_SUBSTRINGS):
            continue
        scored.append((rel_sum[name] / count, name, count))
    # Split by position-in-level into three equal tiers instead of fixed
    # thresholds: the hybrid version is front-loaded, so "appears late" is a
    # relative notion, not an absolute one.
    scored.sort()
    third = max(1, len(scored) // 3)
    for idx, (avg, name, count) in enumerate(scored):
        tier = "early" if idx < third else ("mid" if idx < 2 * third else "late")
        tiers[tier].append({"key": name, "weight": min(count, 30)})

    for tier in tiers.values():
        tier.sort(key=lambda kv: -kv["weight"])
        del tier[MAX_ZOMBIES_PER_TIER:]
    return tiers


def deck_pool(levels):
    decks = []
    seen = set()
    for lv in levels:
        bank = lv.get("PacketBank") or {}
        if str(bank.get("Method", "")).lower() != "preset":
            continue
        names = []
        for entry in (bank.get("Value") or []):
            name = entry.get("PacketName") if isinstance(entry, dict) else entry
            if name:
                names.append(name)
        if not 10 <= len(names) <= 16:
            continue
        key = tuple(sorted(set(names)))
        if key in seen:
            continue
        seen.add(key)
        decks.append(names)
        if len(decks) >= MAX_DECKS:
            break
    return decks


def main():
    if len(sys.argv) != 4:
        print(__doc__)
        return 1
    src, base_path, out_path = sys.argv[1], sys.argv[2], sys.argv[3]
    levels = list(load_levels(src))
    if not levels:
        print("no level JSON found under %s" % src)
        return 1

    with open(base_path, encoding="utf-8") as fh:
        config = json.load(fh)

    tiers = zombie_tiers(levels)
    decks = deck_pool(levels)
    config["zombiePools"] = tiers
    config["decks"] = decks

    os.makedirs(os.path.dirname(out_path) or ".", exist_ok=True)
    with open(out_path, "w", encoding="utf-8", newline="\n") as fh:
        json.dump(config, fh, ensure_ascii=False, indent=2)
        fh.write("\n")

    print("levels=%d early=%d mid=%d late=%d decks=%d -> %s" % (
        len(levels), len(tiers["early"]), len(tiers["mid"]), len(tiers["late"]),
        len(decks), out_path))
    return 0


if __name__ == "__main__":
    sys.exit(main())
