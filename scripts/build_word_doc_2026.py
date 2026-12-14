"""
Generates the Hilda/Hector-compliant Word document:
  docs/IGNITE_Dokumentation_HildaHector_2026.docx
using VorlageHector2023_final.docx as Pandoc --reference-doc and the compiled
BibTeX bibliography (docs/SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.bbl) for exact [n] citations.
"""

import os
import re
import subprocess
import zipfile

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DOCS_DIR = os.path.join(REPO_ROOT, "docs")
TEX_PATH = os.path.join(DOCS_DIR, "SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.tex")
BBL_PATH = os.path.join(DOCS_DIR, "SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.bbl")
REF_DOCX_RAW = os.path.join(REPO_ROOT, "BilderArzt_20261202", "_ref_vorlage", "VorlageHector2023_final.docx")
REF_DOCX = os.path.join(REPO_ROOT, "BilderArzt_20261202", "_ref_vorlage", "VorlageHector2023_clean.docx")
SRC_MD = os.path.join(REPO_ROOT, "BilderArzt_20261202", "_ref_vorlage", "ignite_word_source.md")
OUT_DOCX = os.path.join(DOCS_DIR, "IGNITE_Dokumentation_HildaHector_2026.docx")


def prepare_clean_hector_reference(src_docx: str, dst_docx: str) -> None:
    """Copy VorlageHector2023_final.docx with clean empty headers, titlePg enabled, and airy line/paragraph spacing."""
    empty_hdr = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'
        '<w:hdr xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">'
        '<w:p/></w:hdr>'
    ).encode("utf-8")
    with zipfile.ZipFile(src_docx, "r") as zin, zipfile.ZipFile(dst_docx, "w", zipfile.ZIP_DEFLATED) as zout:
        for item in zin.infolist():
            data = zin.read(item.filename)
            if item.filename in ("word/header1.xml", "word/header2.xml", "word/header3.xml"):
                data = empty_hdr
            elif item.filename == "word/styles.xml":
                st_str = data.decode("utf-8")
                # Airy 1.2x line spacing (288/240) + comfortable paragraph gaps matching PDF
                st_str = re.sub(
                    r'(<w:style[^>]*w:styleId="Standard".*?<w:pPr>)<w:spacing[^/]*/>',
                    r'\1<w:spacing w:before="60" w:after="140" w:line="288" w:lineRule="auto"/>',
                    st_str,
                    count=1,
                    flags=re.S,
                )
                st_str = re.sub(
                    r'(<w:style[^>]*w:styleId="berschrift1".*?<w:pPr>)',
                    r'\1<w:spacing w:before="320" w:after="140"/>',
                    st_str,
                    count=1,
                    flags=re.S,
                )
                st_str = re.sub(
                    r'(<w:style[^>]*w:styleId="berschrift2".*?<w:pPr>.*?)<w:spacing[^/]*/>',
                    r'\1<w:spacing w:before="240" w:after="120"/>',
                    st_str,
                    count=1,
                    flags=re.S,
                )
                data = st_str.encode("utf-8")
            elif item.filename == "word/document.xml":
                doc_str = data.decode("utf-8")
                idx = doc_str.rfind("<w:sectPr")
                if idx != -1:
                    tail = doc_str[idx:]
                    if "<w:titlePg" not in tail:
                        tail = re.sub(r"(<w:sectPr[^>]*>)", r"\1<w:titlePg/>", tail, count=1)
                        doc_str = doc_str[:idx] + tail
                data = doc_str.encode("utf-8")
            zout.writestr(item, data)


def parse_bbl(bbl_path: str):
    with open(bbl_path, "r", encoding="utf-8") as fh:
        raw = fh.read()
    entries = []
    key_to_num = {}
    blocks = re.split(r"\\bibitem\{([^}]+)\}", raw)
    # blocks: [header, key1, body1, key2, body2, ...]
    for i in range(1, len(blocks), 2):
        key = blocks[i].strip()
        body = blocks[i + 1]
        body = re.sub(r"\\end\{thebibliography\}.*", "", body, flags=re.S)
        # Clean LaTeX formatting for readable Word bibliography
        txt = body.replace("\\newblock", " ").replace("~", " ")
        txt = re.sub(r"\{\\em\s+([^}]*)\}", r"*\1*", txt)
        for acc, rep in [
            (r'\{\\"a\}', "ä"), (r'\{\\"o\}', "ö"), (r'\{\\"u\}', "ü"),
            (r'\{\\"A\}', "Ä"), (r'\{\\"O\}', "Ö"), (r'\{\\"U\}', "Ü"),
            (r'\\"a', "ä"), (r'\\"o', "ö"), (r'\\"u', "ü"),
            (r'\\"A', "Ä"), (r'\\"O', "Ö"), (r'\\"U', "Ü"),
            (r'\{\\ss\}', "ß"), (r'\\ss\b', "ß"), (r'\{\\S\}', "§"),
        ]:
            txt = re.sub(acc, rep, txt)
        txt = txt.replace("--", "–").replace("{", "").replace("}", "")
        txt = re.sub(r"\s+", " ", txt).strip()
        num = len(entries) + 1
        key_to_num[key] = num
        entries.append((num, key, txt))
    return key_to_num, entries


def main():
    prepare_clean_hector_reference(REF_DOCX_RAW, REF_DOCX)
    key_to_num, bib_entries = parse_bbl(BBL_PATH)

    def cite_rep(m):
        keys = [k.strip() for k in m.group(1).split(",")]
        nums = [str(key_to_num.get(k, "?")) for k in keys]
        return "[" + ", ".join(nums) + "]"

    # Build clean Hilda/Hector-structured Markdown matching the verified .tex content
    # (1 Einleitung without subsections, 2 Grundlagen/Methoden, 3 Ergebnisse, 4 Diskussion,
    #  5 Zusammenfassung & Ausblick, 6 Literatur, 7 Unterstützungsleistungen & Versicherung, 8 Anhang)
    with open(TEX_PATH, "r", encoding="utf-8") as fh:
        tex = fh.read()

    # Extract prose cleanly via lightweight converter + curated clean sections
    # Actually convert the verified .tex via pandoc to markdown first, then substitute exact [n] citations & Hilda headings!
    tmp_tex = os.path.join(REPO_ROOT, "BilderArzt_20261202", "_ref_vorlage", "tmp_clean.tex")
    # Pre-resolve \cite{...}, \eqref{...}, \ref{...} in tex copy
    label_nums = {
        "fig:architektur": "1",
        "fig:pipeline8": "2",
        "fig:roi_calib": "3",
        "tab:gt_metrics": "1",
        "fig:gt_val": "4",
        "fig:hallux_grid": "5",
        "fig:runtime": "6",
        "fig:clinic_chart": "7",
        "tab:3cam_benchmark": "2",
        "fig:3cam_bench": "8",
        "fig:m2p01_finger": "9",
        "fig:t1020_gf346_grid": "10",
        "fig:roi_atlas": "11",
        "fig:3saeulen": "12",
        "tab:app_m1": "3",
        "tab:app_m2": "4",
        "tab:ki_transparenz": "5",
        "eq:steboltz": "(2)",
    }

    cleaned = tex
    cleaned = re.sub(r"\\newcommand\{\\Jufo[^}]+\}\{[^\n]+\}\n?", "", cleaned)
    cleaned = re.sub(r"\\cite\{([^}]+)\}", cite_rep, cleaned)
    cleaned = re.sub(r"\\eqref\{([^}]+)\}", lambda m: label_nums.get(m.group(1), "(?)"), cleaned)
    cleaned = re.sub(r"\\ref\{([^}]+)\}", lambda m: label_nums.get(m.group(1), "?"), cleaned)
    # Remove titlepage & frontmatter commands so Pandoc converts clean body
    cleaned = re.sub(r"\\begin\{titlepage\}.*?\\end\{titlepage\}", "", cleaned, flags=re.S)
    cleaned = cleaned.replace(r"\JufoVerfasser", "Jona Noack")
    cleaned = cleaned.replace(r"\JufoBetreuer", "Joachim Götz")
    cleaned = cleaned.replace(r"\bibliography{quellen}", "")
    cleaned = cleaned.replace(r"\bibliographystyle{unsrt}", "")
    cleaned = cleaned.replace(r"\tableofcontents", "")
    cleaned = cleaned.replace(r"\clearpage", "")
    cleaned = re.sub(r"\\pagenumbering\{[^}]+\}", "", cleaned)
    cleaned = re.sub(r"\\setcounter\{[^}]+\}\{[^}]+\}", "", cleaned)
    cleaned = re.sub(r"\\addcontentsline\{[^}]+\}\{[^}]+\}\{[^}]+\}", "", cleaned)
    cleaned = re.sub(r"\\label\{[^}]+\}", "", cleaned)

    with open(tmp_tex, "w", encoding="utf-8") as fh:
        fh.write(cleaned)

    tmp_md = os.path.join(REPO_ROOT, "BilderArzt_20261202", "_ref_vorlage", "pandoc_body.md")
    subprocess.run(
        ["pandoc", tmp_tex, "--from=latex", "--to=markdown+tex_math_dollars+pipe_tables-raw_html", "--wrap=none", "-o", tmp_md],
        check=True,
    )
    with open(tmp_md, "r", encoding="utf-8") as fh:
        body_md = fh.read()

    # Ensure any remaining HTML <figure> blocks become pure Markdown images
    def fig_html_to_md(m):
        block = m.group(0)
        src_m = re.search(r'src="([^"]+)"', block)
        cap_m = re.search(r'<figcaption>(.*?)</figcaption>', block, flags=re.S)
        src = src_m.group(1) if src_m else ""
        cap = re.sub(r"<[^>]+>", "", cap_m.group(1)).strip() if cap_m else ""
        cap = re.sub(r"\s+", " ", cap)
        return f"\n![{cap}]({src})\n" if src else ""

    body_md = re.sub(r"<figure[^>]*>.*?</figure>", fig_html_to_md, body_md, flags=re.S)
    # Remove Pandoc fenced-div wrappers (any number of colons) cleanly
    body_md = re.sub(r"^:{3,}.*$", "", body_md, flags=re.M)

    # Insert numbered Bibliography before Unterstützungsleistungen
    bib_md_lines = ["# Literaturverzeichnis\n"]
    for num, _key, txt in bib_entries:
        bib_md_lines.append(f"[{num}] {txt}\n")
    bib_md = "\n".join(bib_md_lines)

    body_md = body_md.replace("# Quellen- und Literaturverzeichnis", bib_md)
    # Keep {width=...} in cover header_md while removing raw width attrs from body_md
    body_md = re.sub(r"\{width=\"[^\"]*\"\}", "", body_md)

    header_md = """---
lang: "de-DE"
toc-title: "Inhaltsverzeichnis"
---

![](images/logo_hilda_gymnasium.png){width=16cm}

::: {custom-style="Titel"}
IGNITE Medical Imaging Suite
:::

::: {custom-style="Untertitel"}
Berührungslose Früherkennung berufsbedingter Fuß-, Venen- und Handdurchblutungsstörungen mittels deterministischer Infrarot-Thermografie im 3-Klassen-Kamerabenchmark
:::

![](images/jufo_cover_hero_thermografie.png){width=13.5cm}

::: {custom-style="Untertitel"}
Schriftliche Arbeit — Jugend forscht 2026 (Fachgebiet Arbeitswelt)
:::

::: {custom-style="Autorendaten"}
**Verfasser:** Jona Noack

**Schule:** Hilda-Gymnasium Pforzheim (Klasse 10b)

**Wettbewerb:** Jugend forscht 2026 · Fachgebiet Arbeitswelt (Pforzheim/Enz · Baden-Württemberg)

**Betreuung:** Joachim Götz (Hilda-Gymnasium Pforzheim)

**Förderung:** Programm *mikromakro*, Landesstiftung Baden-Württemberg (Projekt-Nr. 1.46.700.301)
:::

```{=openxml}
<w:p><w:r><w:br w:type="page"/></w:r></w:p>
```

**Versicherung (Selbstständigkeitserklärung):** Ich versichere, dass ich diese schriftliche Arbeit selbstständig und nur mit den angegebenen Hilfsmitteln angefertigt habe und dass ich alle Stellen, die dem Wortlaut oder dem Sinn nach anderen Werken entnommen sind, durch Angabe der Quellen als Entlehnung kenntlich gemacht habe.

"""

    full_md = header_md + "\n" + body_md
    with open(SRC_MD, "w", encoding="utf-8") as fh:
        fh.write(full_md)

    subprocess.run(
        [
            "pandoc",
            SRC_MD,
            "--from=markdown+tex_math_dollars+pipe_tables",
            f"--reference-doc={REF_DOCX}",
            f"--resource-path={DOCS_DIR}",
            "--toc",
            "--toc-depth=3",
            "-o",
            OUT_DOCX,
        ],
        check=True,
    )

    # Relocate Pandoc's leading TOC <w:sdt>...</w:sdt> to AFTER the cover page break
    tmp_docx = OUT_DOCX + ".tmp"
    with zipfile.ZipFile(OUT_DOCX, "r") as zin, zipfile.ZipFile(tmp_docx, "w", zipfile.ZIP_DEFLATED) as zout:
        for item in zin.infolist():
            data = zin.read(item.filename)
            if item.filename == "word/document.xml":
                doc_str = data.decode("utf-8")
                sdt_m = re.search(r"<w:sdt>.*?</w:sdt>", doc_str, flags=re.S)
                br_tag = '<w:p><w:r><w:br w:type="page"/></w:r></w:p>'
                if sdt_m and br_tag in doc_str and sdt_m.start() < doc_str.find(br_tag):
                    sdt_xml = sdt_m.group(0)
                    doc_str = doc_str[:sdt_m.start()] + doc_str[sdt_m.end():]
                    doc_str = doc_str.replace(br_tag, br_tag + sdt_xml + br_tag, 1)
                data = doc_str.encode("utf-8")
            zout.writestr(item, data)
    os.replace(tmp_docx, OUT_DOCX)

    # Verify generated .docx structure & embedded media
    with zipfile.ZipFile(OUT_DOCX, "r") as z:
        names = z.namelist()
        media = [n for n in names if n.startswith("word/media/")]
        doc_xml = z.read("word/document.xml").decode("utf-8", errors="ignore")
        assert "word/document.xml" in names and len(doc_xml) > 5000
        unresolved = re.findall(r"\[[?]+\]|\\cite|\\ref", doc_xml)
    print(f"Built {OUT_DOCX} ({os.path.getsize(OUT_DOCX)//1024} KB), media={len(media)}, unresolved={len(unresolved)}")


if __name__ == "__main__":
    main()
