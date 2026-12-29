"""Build the offline guide from the project's small Markdown subset with Python 3."""

import argparse
import base64
import html
import re
from pathlib import Path
from xml.etree import ElementTree as ET

HERE = Path(__file__).resolve().parent
SOURCE = HERE.parent / "玩家图文指南.md"
OUTPUT = HERE / "OctoCN-玩家图文指南.html"


def inline(text):
    value = html.escape(text)
    value = re.sub(r"\*\*([^*]+)\*\*", r"<strong>\1</strong>", value)
    value = re.sub(r"`([^`]+)`", r"<code>\1</code>", value)
    return re.sub(r"\[([^\]]+)\]\(#([\w-]+)\)", r'<a href="#\2">\1</a>', value)


def figure(caption, path):
    file = (SOURCE.parent / path).resolve()
    if SOURCE.parent not in file.parents:
        raise ValueError("Image outside docs")
    mime = {".png": "image/png", ".svg": "image/svg+xml"}[file.suffix]
    image = file.read_bytes()
    if file.suffix == ".svg":
        ET.fromstring(image)
    encoded = base64.b64encode(image).decode("ascii")
    description, _, detail = caption.partition("。")
    return (f'<figure><img src="data:{mime};base64,{encoded}" alt="{html.escape(caption)}">'
            f'<figcaption><b>{html.escape(description)}</b>{html.escape(detail)}</figcaption></figure>')


def table(rows):
    headings, bars, *body = [[part.strip() for part in row.strip("|").split("|")] for row in rows]
    if not all(part == "---" for part in bars) or any(len(row) != len(headings) for row in body):
        raise ValueError("Invalid guide table")
    cols = "".join(f'<th scope="col">{inline(h)}</th>' for h in headings)
    result = [f"<table><thead><tr>{cols}</tr></thead><tbody>"]
    for row in body:
        cells = "".join(f"<td>{inline(cell)}</td>" for cell in row[1:])
        result.append(f'<tr><th scope="row">{inline(row[0])}</th>{cells}</tr>')
    return "\n".join(result + ["</tbody></table>"])


def build():
    title, platform, download, *blocks = SOURCE.read_text(encoding="utf-8").strip().split("\n\n")
    if not title.startswith("# ") or f"(guide/{OUTPUT.name})" not in download:
        raise ValueError("Check the title and offline download link")
    nav, body = [], []
    for block in blocks:
        rows = block.splitlines()
        picture = re.fullmatch(r"!\[([^\]]+)\]\(([^()]+)\)", block)
        if block.startswith("## "):
            if nav:
                body.append("</section>")
            name = html.escape(block[3:])
            number = f"{len(nav) + 1:02d}"
            nav.append(f'<a href="#{name}"><span>{number}</span>{name}</a>')
            body.append(f'<section id="{name}"><h2><small>{number}</small>{name}</h2>')
        elif block.startswith("### "):
            body.append(f"<h3>{inline(block[4:])}</h3>")
        elif picture:
            body.append(figure(*picture.groups()))
        elif block.startswith("> "):
            body.append(f'<aside>{inline(block[2:])}</aside>')
        elif block.startswith("|"):
            body.append(table(rows))
        elif re.match(r"\d+\. ", block):
            steps = [re.fullmatch(r"(\d+)\. (.+)", row) for row in rows]
            if not all(steps):
                raise ValueError("Each step must take one Markdown line")
            body.append(f'<ol start="{steps[0][1]}">')
            body.extend(f'<li value="{step[1]}">{inline(step[2])}</li>' for step in steps)
            body.append("</ol>")
        else:
            body.append(f"<p>{inline(block)}</p>")
    body.append("</section>")
    page = (HERE / "page.html.in").read_text(encoding="utf-8")
    for key, value in (("TITLE", html.escape(title[2:])), ("PLATFORM", html.escape(platform)),
                       ("NAV", "\n".join(nav)), ("BODY", "\n".join(body))):
        page = page.replace("{{" + key + "}}", value)
    ids = re.findall(r' id="([^"]+)"', page)
    links = re.findall(r' href="([^"]+)"', page)
    if len(set(ids)) != len(ids) or any(not url.startswith("#") or url[1:] not in ids for url in links):
        raise ValueError("Duplicate section or broken offline link")
    return page.encode("utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="check without overwriting the offline file")
    args = parser.parse_args()
    rendered = build()
    if args.check:
        if OUTPUT.read_bytes().replace(b"\r\n", b"\n") != rendered:
            raise SystemExit("Offline guide out of date. Run python -B docs/guide/render.py")
    else:
        OUTPUT.write_bytes(rendered)
    print(f"{OUTPUT.name}  {len(rendered):,} bytes")
