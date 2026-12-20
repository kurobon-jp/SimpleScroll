"""Prepare baseline/current isolated projects. Requires the repository's installed Unity editor."""
import argparse
import hashlib
import io
import json
import shutil
import subprocess
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
WORK = ROOT / "Temp" / "scroll-performance"
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--baseline", default="f8e0cd079e26a19159f8ec16e74d5766639c853e",
                    help="Git revision to compare against (defaults to the recorded pre-change runtime)")
args = parser.parse_args()
BASELINE = subprocess.check_output(["git", "rev-parse", "--verify", args.baseline + "^{commit}"], cwd=ROOT).decode().strip()
runtime_archive = subprocess.check_output(["git", "archive", "--format=zip", BASELINE, "Assets/Runtime"], cwd=ROOT)
harness = (Path(__file__).parent / "ScrollPerformanceComparison.cs").read_text(encoding="utf-8")
manifest = {
    "baseline_commit": BASELINE,
    "clock_substitution": "Scroller.Update(Time.unscaledDeltaTime) -> Scroller.Update(1f / 60f), in both isolated BaseScroll copies only",
    "method": "Unity 2022.1 batch PlayMode, Stopwatch, GC.GetAllocatedBytesForCurrentThread, 7 batch samples, warmed typed delegates",
    "allocation_measurement": "Thread byte counter is unsupported (calibrated: always zero). Use separate GC.Alloc marker EVENT COUNTS; marker duration is not byte size. CPU recording runs do not enable the recorder.",
    "current_runtime_sha256": {},
}
for source in sorted((ROOT / "Assets/Runtime").rglob("*.cs")):
    manifest["current_runtime_sha256"][source.relative_to(ROOT).as_posix()] = hashlib.sha256(source.read_bytes()).hexdigest()

for variant in ("baseline", "current"):
    project = WORK / variant
    (project / "Assets").mkdir(parents=True, exist_ok=True)
    if variant == "baseline":
        with zipfile.ZipFile(io.BytesIO(runtime_archive)) as archive:
            archive.extractall(project)
    else:
        shutil.copytree(ROOT / "Assets/Runtime", project / "Assets/Runtime", dirs_exist_ok=True)
    shutil.copytree(ROOT / "Packages", project / "Packages", dirs_exist_ok=True)
    shutil.copytree(ROOT / "ProjectSettings", project / "ProjectSettings", dirs_exist_ok=True)
    base = project / "Assets/Runtime/BaseScroll.cs"
    text = base.read_text(encoding="utf-8-sig")
    needle = "Scroller.Update(Time.unscaledDeltaTime)"
    if text.count(needle) != 1:
        raise RuntimeError(f"Expected one clock substitution in {variant}")
    base.write_bytes(text.replace(needle, "Scroller.Update(1f / 60f)").encode("utf-8"))
    tests = project / "Assets/Benchmarks"
    tests.mkdir(exist_ok=True)
    (tests / "Scroll.Performance.Benchmarks.asmdef").write_text(json.dumps({
        "name": "Scroll.Performance.Benchmarks", "references": ["Unity.SimpleScroll"],
        "optionalUnityReferences": ["TestAssemblies"], "autoReferenced": False,
    }), encoding="utf-8")
    (tests / "ScrollPerformanceComparison.cs").write_bytes(
        (("#define BENCH_CURRENT\n" if variant == "current" else "") + harness).encode("utf-8"))

(Path(__file__).parent / "manifest.json").write_text(json.dumps(manifest, indent=2), encoding="utf-8")
print(json.dumps({"baseline": BASELINE, "work": str(WORK)}, indent=2))
