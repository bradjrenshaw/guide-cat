"""Print the unique errors (and the success line) from a dotnet build log, paths shortened."""
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")) + os.sep
seen = set()
with open(sys.argv[1], encoding="utf-8", errors="replace") as f:
    for line in f:
        if " error " in line or "Build succeeded" in line or (len(sys.argv) > 2 and " warning " in line):
            line = re.sub(r" \[C:[^\]]*\]", "", line).replace(ROOT, "").strip()
            if line not in seen:
                seen.add(line)
                print(line[:260])
