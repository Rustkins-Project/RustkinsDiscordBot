"""Check the global and HTTP/host coverage thresholds against LLVM's JSON summary."""
import json
from pathlib import Path
import sys


def module(filename):
    return filename.replace("\\", "/").rsplit("/src/", 1)[-1]


def api(path):
    return path in {
        "config.rs", "main.rs", "lib.rs", "http.rs", "discord.rs", "questions/api.rs",
        "github/webhook.rs", "activity.rs", "retention.rs", "questions.rs",
        "github/pull_requests.rs", "github/infrastructure.rs", "github/workflow.rs",
    } or path.startswith("discord/")


data = json.loads(Path(sys.argv[1]).read_text())["data"][0]
metric = sys.argv[2]
bounds = {"lines": (80, 65), "branches": (65, 55)}[metric]
rows = {module(f["filename"]): f["summary"][metric] for f in data["files"]}
rows = {p: r for p, r in rows.items() if not p.endswith("fixtures.rs")}
if not {"http.rs", "main.rs", "discord/forums.rs", "queue.rs"}.issubset(rows):
    sys.exit("Coverage report lacks required source files")
failed = False
for label, minimum, subset in [
    ("Global", bounds[0], rows),
    ("HTTP, Discord and host", bounds[1], [path for path in rows if api(path)]),
]:
    count = sum(rows[path]["count"] for path in subset)
    covered = sum(rows[path]["covered"] for path in subset)
    if not count:
        sys.exit(f"No {metric} in the coverage report")
    percent = 100 * covered / count
    print(f"- {label} {metric} — {covered}/{count} ({percent:.2f}%, minimum {minimum}%)")
    failed |= percent < minimum
sys.exit(int(failed))
