#!/usr/bin/env python3
"""Pilot converter: a Core class's instance fluent setters -> generic extension members.

Sketch for the decision in docs/design/ImplementationPlan-1.19.md (D13, proposed). It handles the common shape and reports
the rest for hand conversion; it is not a general C# rewriter (a full migration would use Roslyn, see D13).

For each `public <Class> SetX(T value) { ...; return this; }` whose property has `set => SetX(value);`:
  * the body moves into the property's setter (`return this;` -> `return;`, the parameter renamed to `value`);
  * the method goes, and `extension<T>(T receiver) where T : <Class> { public T SetX(T value) { receiver.X = value; return receiver; } }`
    is printed for the extension class, with the method's XML doc (unqualified member crefs qualified with the class);
  * `public new <Class> SetX(...) { base.SetX(...); return this; }` forwarding wrappers are deleted.
Everything else named Set* is listed as "manual".

Usage: fluent_extensions.py <file.cs> <ClassName> [--write]   (prints the extension members to stdout)
"""
import re
import sys

METHOD = re.compile(
    r"(?P<doc>(?:    ///.*\n)*)    public (?P<new>new )?(?P<ret>[\w.]+) (?P<name>Set\w+)\((?P<params>[^)]*)\)\n"
    r"    \{\n(?P<body>(?:(?!    \}\n).*\n)*?)    \}\n\n?")
FORWARD = re.compile(
    r"(?P<doc>(?:    ///.*\n)*)    public new (?P<ret>\w+) (?P<name>Set\w+)\((?P<params>[^)]*)\) \{ base\.(?P=name)\(\w+\); return this; \}\n\n?")
ANY_SETTER = re.compile(r"public (?:new |virtual |override )?[\w.]+ (Set\w+)\(")


def main() -> None:
    path, cls = sys.argv[1], sys.argv[2]
    write = "--write" in sys.argv
    src = open(path, encoding="utf-8").read()
    members = set(re.findall(r"public [\w.?<>\[\], ]+? (\w+)\s*(?:\{|\(|=>)", src))
    extensions, manual = [], []

    for m in list(FORWARD.finditer(src)):
        src = src.replace(m.group(0), "", 1)
        print(f"// deleted forwarding wrapper {m.group('name')}", file=sys.stderr)

    for m in list(METHOD.finditer(src)):
        name, ret, params = m.group("name"), m.group("ret"), m.group("params").strip()
        prop = name[3:]
        param = re.fullmatch(r"(?:params )?([\w.?<>\[\], ]+?) (\w+)", params)
        setter = re.search(rf"set => {name}\(value\);", src)
        if m.group("new") or ret != cls or not param or "," in params or setter is None:
            manual.append(name)
            continue
        ptype, pname = param.group(1), param.group(2)
        body = m.group("body")
        if pname != "value":
            body = re.sub(rf"\b{pname}\b", "value", body)
        lines = body.rstrip("\n").split("\n")
        if lines and lines[-1].strip() == "return this;":
            lines.pop()
        body = "\n".join(lines).replace("return this;", "return;")
        # `return Other(...);` (a helper returning this) cannot go into a void setter: by hand.
        if not body.strip() or re.search(r"\breturn [^;]", body):
            manual.append(name)
            continue
        block = "\n".join(("    " + line) if line.strip() else line for line in body.split("\n"))
        src = src.replace(m.group(0), "", 1)
        # Single-line property: `{ get => x; set => SetX(value); }` -> multi-line.
        one_line = re.search(rf"(?P<indent>    )(?P<head>public [^\n{{]+ {prop}) \{{ get => (?P<get>[^;]+); set => {name}\(value\); \}}\n", src)
        if one_line:
            src = src.replace(one_line.group(0),
                              f"    {one_line.group('head')}\n    {{\n        get => {one_line.group('get')};\n        set\n        {{\n{block}\n        }}\n    }}\n", 1)
        else:
            src = src.replace(f"        set => {name}(value);\n", f"        set\n        {{\n{block}\n        }}\n", 1)
        doc = re.sub(r'cref="(\w+)"', lambda c: f'cref="{cls}.{c.group(1)}"' if c.group(1) in members else c.group(0), m.group("doc"))
        doc = doc.replace("    ///", "        ///")
        extensions.append(f"{doc}        public T {name}({ptype} value)\n        {{\n            receiver.{prop} = value;\n            return receiver;\n        }}\n")

    manual += [n for n in ANY_SETTER.findall(src) if n not in manual]
    if write:
        open(path, "w", encoding="utf-8").write(src)
    print(f"    extension<T>(T receiver) where T : {cls}\n    {{")
    print("\n".join(extensions), end="")
    print("    }")
    print(f"// manual: {', '.join(sorted(set(manual)))}", file=sys.stderr)


if __name__ == "__main__":
    main()
