"""Compare the fields of incoming commands in two `--verbose` spike logs.

Usage: python3 diff-fields.py ts3.log ts6.log

Prints, per command or notification seen in either log, which fields only the second
log has ("extra") and which only the first log has ("missing"). Only commands that
occurred during the spike run are compared.
"""
import re
import sys


def fields_per_command(path):
    fields = {}
    with open(path, encoding="utf-8", errors="replace") as log:
        for line in log:
            match = re.search(r"\[I\] (\S+) (.*)$", line)
            if not match:
                continue
            name, rest = match.groups()
            for part in re.split(r"[ |]", rest):
                key = part.split("=", 1)[0]
                if re.fullmatch(r"[a-z_]+", key):
                    fields.setdefault(name, set()).add(key)
    return fields


def main(first, second):
    a, b = fields_per_command(first), fields_per_command(second)
    for name in sorted(a.keys() | b.keys()):
        if name not in b:
            print(f"{name}: only in {first}")
        elif name not in a:
            print(f"{name}: only in {second}")
        elif a[name] != b[name]:
            print(f"{name}: extra={sorted(b[name] - a[name])} missing={sorted(a[name] - b[name])}")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2])
