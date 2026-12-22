#!/usr/bin/env python3
"""Checks that your addon's scripts can live next to Superuser's. Run it before you publish:

    python3 check-addon.py path/to/your-addon

s&box puts the scripts of all mounted addons into one tree and one set of class names. A class name or a file path that
Superuser already uses can stop both addons from loading. superuser-names.txt lists what this Superuser uses.
"""
import pathlib
import re
import sys

CLASS = re.compile(r"^\s*(?:public |internal )?(?:static |sealed |abstract |partial )*(?:class|struct|enum|interface|record) ([A-Za-z_]\w*)", re.M)


def main():
    if len(sys.argv) != 2:
        print(__doc__)
        return 2
    addon = pathlib.Path(sys.argv[1])
    code = next((folder for folder in addon.glob("Assets/*") if folder.name.lower() == "code"), None)
    if code is None:
        print(f"There is no Assets/Code folder in {addon}.")
        return 2
    paths, classes = set(), set()
    for line in (pathlib.Path(__file__).parent / "superuser-names.txt").read_text(encoding="utf-8").splitlines():
        kind, name = line.split(" ", 1)
        (paths if kind == "path" else classes).add(name)

    problems, seen, folders = [], {}, set()
    scripts = sorted(code.rglob("*.csx"))
    for script in scripts:
        path = "code/" + script.relative_to(code).as_posix().lower()
        if path in paths:
            problems.append(f"{script}: Superuser has a script at this path. Use a folder of your own.")
        inside = script.relative_to(code).parts
        folders.add(inside[0].lower() if len(inside) > 1 else "")
        for name in CLASS.findall(script.read_text(encoding="utf-8-sig")):
            if name in classes:
                problems.append(f"{script}: Superuser has a class named {name}. Start your class names with a prefix of your own.")
            if name in seen:
                problems.append(f"{script}: the class {name} is also in {seen[name]}.")
            seen[name] = script
    if "" in folders or len(folders) > 1:
        problems.append(f"Keep every script in one folder of your own, such as {code / 'youraddon'}: other addons share this tree.")
    if not scripts:
        problems.append(f"There are no .csx files in {code}.")
    for problem in problems:
        print(problem)
    print(f"{len(problems)} problem(s)." if problems else f"{len(scripts)} scripts checked: no name or path is used by Superuser.")
    return 1 if problems else 0


sys.exit(main())
