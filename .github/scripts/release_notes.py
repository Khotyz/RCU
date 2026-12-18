import re
import sys


def parse_args(argv):
    src, out = argv[1], argv[2]
    flags = {"windows": True, "linux": True}
    for i, a in enumerate(argv):
        if a in ("--windows", "--linux") and i + 1 < len(argv):
            flags[a[2:]] = argv[i + 1].lower() == "true"
    return src, out, flags


def classify(text):
    m = re.match(r"^(Windows|Linux):\s*(.*)$", text, re.S)
    if m:
        body = m.group(2)
        return m.group(1).lower(), body[:1].upper() + body[1:]
    m = re.match(r"^(Windows|Linux)\b", text)
    if m:
        return m.group(1).lower(), text
    return "all", text


def main():
    src, out, flags = parse_args(sys.argv)
    section = None
    order = []
    items = []
    for line in open(src, encoding="utf-8").read().splitlines():
        h = re.match(r"^###\s+(.*)$", line)
        if h:
            section = h.group(1).strip()
            if section not in order:
                order.append(section)
            continue
        if line.startswith("\u2022"):
            platform, text = classify(line[1:].strip())
            items.append([section, platform, text])
        elif line.strip() and items:
            items[-1][2] += " " + line.strip()

    titles = {
        "New": "\u2728 New",
        "Improved": "\U0001F527 Improved",
        "Fixed": "\U0001F41E Fixed",
        "Removed": "\U0001F5D1\uFE0F Removed",
        "Known": "\u26A0\uFE0F Known issues",
    }
    ranked = [n for n in ("New", "Improved", "Fixed", "Removed", "Known") if n in order]
    ranked += [n for n in order if n not in ranked]

    def block(platforms, level):
        lines = []
        for name in ranked:
            bullets = [t for s, p, t in items if s == name and p in platforms]
            if not bullets:
                continue
            lines.append("#" * level + " " + titles.get(name, name))
            lines.append("")
            lines.extend("\u2022 " + b + "  " for b in bullets)
            lines.append("")
        return lines

    def group(title, platforms):
        body = block(platforms, 3)
        return ["## " + title, ""] + body if body else []

    result = []
    both = flags["windows"] and flags["linux"]
    if both:
        result += group("\U0001F30D All platforms", {"all"})
        result += group("\U0001FA9F Windows", {"windows"})
        result += group("\U0001F427 Linux", {"linux"})
    elif flags["windows"]:
        result.append("Windows release. The Linux version is unchanged and stays on its last release.")
        result.append("")
        result += group("\U0001FA9F Windows", {"all", "windows"})
    elif flags["linux"]:
        result.append("Linux release. The Windows version is unchanged and stays on its last release.")
        result.append("")
        result += group("\U0001F427 Linux", {"all", "linux"})

    open(out, "w", encoding="utf-8").write("\n".join(result).rstrip() + "\n")


main()
