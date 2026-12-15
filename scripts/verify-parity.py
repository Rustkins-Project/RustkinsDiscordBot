"""Check that each legacy scenario maps to a Rust test that ran successfully."""
from pathlib import Path
import re
import sys

register = Path("docs/04-registre-tests-rust.md").read_text(encoding="utf-8")
tests = Path(sys.argv[1]).read_text(encoding="utf-8")
passed = {name.split("::")[-1] for name in re.findall(r"^test (\S+) \.\.\. ok$", tests, re.M)}
scenarios = re.findall(r"^- \[x\] (P\d{2}-[UI]\d{2}) .* → \[`(\w+)`\]\(\.\./([^)]+)\)$", register, re.M)
if len(scenarios) != 144 or len({case for case, _, _ in scenarios}) != 144:
    sys.exit("Expected 144 distinct scenarios in the parity register")
for case, function, path in scenarios:
    if (function not in passed or case.lower().replace("-", "_") not in function
            or f"fn {function}(" not in Path(path).read_text(encoding="utf-8")):
        sys.exit(f"{case} lacks a passing Rust test at {path}::{function}")
print(f"Verified {len(scenarios)} scenarios in {len({f for _, f, _ in scenarios})} Rust tests")
