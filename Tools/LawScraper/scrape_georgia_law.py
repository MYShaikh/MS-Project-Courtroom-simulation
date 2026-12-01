"""
Georgia law scraper for the Courtroom Simulation project.

A stand-alone research tool. It is NOT part of the game: Unity only reads the Assets/ and Packages/ folders, so this
folder (Tools/LawScraper) is never imported, built or run by the game, and the game never calls it. It reads the game's
case files (Assets/Scripts/CourtCases.cs) but never writes to them.

What it does, each time you run it:
  1. Scrapes the current text of the Georgia statutes the cases rely on, plus the Georgia DFCS page on child abuse
     and neglect, politely (it obeys robots.txt and waits between requests).
  2. Saves everything with the source address, the date it was retrieved and a fingerprint (SHA-256) of the text:
     output/georgia_law.json (for programs) and output/georgia_law.md (for people).
  3. Compares with the previous run and says which sources CHANGED, so you know when the law or guidance was updated.
  4. Checks the game's case files against the law: every O.C.G.A. citation in CourtCases.cs is matched to the scraped
     subsection, and output/law_check.md shows the case file's wording next to the official wording with a score for
     how much of the case file's wording the statute supports.

Run:   pip install -r requirements.txt
       python scrape_georgia_law.py            (scrape + check)
       python scrape_georgia_law.py --check-only   (re-check the case files against the last scrape, no internet)
"""

import argparse
import hashlib
import json
import re
import sys
import time
from datetime import datetime, timezone
from pathlib import Path
from urllib.parse import urlparse
from urllib.robotparser import RobotFileParser

import requests
from bs4 import BeautifulSoup

HERE = Path(__file__).resolve().parent
OUTPUT = HERE / "output"
CASES_FILE = HERE.parent.parent / "Assets" / "Scripts" / "CourtCases.cs"

USER_AGENT = "CourtroomSimulation-LawScraper/1.0 (educational research tool)"
DELAY_SECONDS = 2.0          # pause between requests to the same site
TIMEOUT_SECONDS = 30

# Statutes the cases rely on, plus related child-welfare law. FindLaw hosts the Georgia Code and its robots.txt allows
# these pages. (Justia blocks automated access, so it is not used.)
FINDLAW = "https://codes.findlaw.com/ga/"
STATUTES = [
    ("16-5-70", "Cruelty to children", FINDLAW + "title-16-crimes-and-offenses/ga-code-sect-16-5-70/"),
    ("16-5-60", "Reckless conduct", FINDLAW + "title-16-crimes-and-offenses/ga-code-sect-16-5-60/"),
    ("15-11-2", "Juvenile Code definitions (includes \"neglect\")", FINDLAW + "title-15-courts/ga-code-sect-15-11-2/"),
    ("19-7-5", "Reporting of child abuse", FINDLAW + "title-19-domestic-relations/ga-code-sect-19-7-5/"),
]
PAGES = [
    ("dfcs-abuse-neglect", "Georgia DFCS: Child Abuse & Neglect",
     "https://dfcs.georgia.gov/services/child-abuse-neglect"),
]

STOPWORDS = set("""a an and are as at be by for from has have in is it its of on or such that the this to was were
when where which who will with any person persons shall""".split())


# ----------------------------------------------------------------------------------------------------------------------
# Polite fetching
# ----------------------------------------------------------------------------------------------------------------------
class PoliteFetcher:
    def __init__(self):
        self.session = requests.Session()
        self.session.headers["User-Agent"] = USER_AGENT
        self.robots = {}
        self.last_request = {}

    def allowed(self, url):
        host = urlparse(url).scheme + "://" + urlparse(url).netloc
        if host not in self.robots:
            rp = RobotFileParser()
            try:
                r = self.session.get(host + "/robots.txt", timeout=TIMEOUT_SECONDS)
                rp.parse(r.text.splitlines() if r.status_code == 200 else [])
            except requests.RequestException:
                rp.parse([])
            self.robots[host] = rp
        return self.robots[host].can_fetch(USER_AGENT, url)

    def get(self, url):
        if not self.allowed(url):
            raise PermissionError("robots.txt does not allow " + url)
        host = urlparse(url).netloc
        wait = DELAY_SECONDS - (time.time() - self.last_request.get(host, 0))
        if wait > 0:
            time.sleep(wait)
        self.last_request[host] = time.time()
        r = self.session.get(url, timeout=TIMEOUT_SECONDS)
        r.raise_for_status()
        if "charset" not in r.headers.get("Content-Type", "").lower():
            r.encoding = r.apparent_encoding     # the server didn't say; detect it so quotes and § come out right
        return r.text


# ----------------------------------------------------------------------------------------------------------------------
# Parsing
# ----------------------------------------------------------------------------------------------------------------------
def clean(text):
    return re.sub(r"\s+", " ", text).strip()


def parse_statute(html):
    """Returns (heading, [subsection texts]) from a FindLaw Georgia Code page."""
    soup = BeautifulSoup(html, "html.parser")
    body = soup.select_one(".codes-content")
    if body is None:
        raise ValueError("statute text not found on the page (the site layout may have changed)")
    # Only top-level subsections: nested paragraphs, e.g. (a)(1), are already inside their parent's text.
    parts = [clean(d.get_text(" ")) for d in body.find_all("div", class_="subsection", recursive=False)]
    if not parts:  # a section with no lettered subsections
        for junk in body.select(".codes-controls, .cite-this-article"):
            junk.decompose()
        parts = [clean(body.get_text(" "))]
    h1 = soup.find("h1")
    return (clean(h1.get_text(" ")) if h1 else ""), [p for p in parts if p]


def parse_page(html):
    """Main readable text of an ordinary web page."""
    soup = BeautifulSoup(html, "html.parser")
    for junk in soup(["script", "style", "nav", "header", "footer", "form", "noscript"]):
        junk.decompose()
    main = soup.find("main") or soup.find("article") or soup.body
    blocks = [clean(el.get_text(" ")) for el in main.find_all(["h1", "h2", "h3", "p", "li"])]
    return [b for b in blocks if len(b) > 2]


def subsection(parts, letter):
    """The text of subsection (letter), e.g. 'c', or None."""
    for p in parts:
        if p.startswith("(" + letter + ")"):
            return p
    return None


def fingerprint(texts):
    return hashlib.sha256("\n".join(texts).encode("utf-8")).hexdigest()


# ----------------------------------------------------------------------------------------------------------------------
# Scraping
# ----------------------------------------------------------------------------------------------------------------------
def scrape():
    fetcher = PoliteFetcher()
    now = datetime.now(timezone.utc).isoformat(timespec="seconds")
    results = []
    for section, name, url in STATUTES:
        print("  O.C.G.A. " + section + " ... ", end="", flush=True)
        try:
            heading, parts = parse_statute(fetcher.get(url))
            results.append({"id": section, "kind": "statute", "name": name, "heading": heading, "url": url,
                            "retrieved": now, "text": parts, "sha256": fingerprint(parts)})
            print(str(len(parts)) + " subsections")
        except Exception as e:  # keep going; one bad page should not stop the rest
            results.append({"id": section, "kind": "statute", "name": name, "url": url, "retrieved": now,
                            "error": str(e)})
            print("FAILED: " + str(e))
    for pid, name, url in PAGES:
        print("  " + name + " ... ", end="", flush=True)
        try:
            blocks = parse_page(fetcher.get(url))
            results.append({"id": pid, "kind": "page", "name": name, "url": url, "retrieved": now,
                            "text": blocks, "sha256": fingerprint(blocks)})
            print(str(len(blocks)) + " text blocks")
        except Exception as e:
            results.append({"id": pid, "kind": "page", "name": name, "url": url, "retrieved": now, "error": str(e)})
            print("FAILED: " + str(e))
    return results


def compare_with_previous(results, previous):
    old = {r["id"]: r.get("sha256") for r in previous}
    for r in results:
        if "error" in r:
            r["status"] = "failed"
        elif r["id"] not in old:
            r["status"] = "new"
        elif old[r["id"]] != r["sha256"]:
            r["status"] = "CHANGED since last run"
        else:
            r["status"] = "unchanged"


def write_reference(results):
    OUTPUT.mkdir(exist_ok=True)
    (OUTPUT / "georgia_law.json").write_text(json.dumps(results, indent=2, ensure_ascii=False), encoding="utf-8")
    lines = ["# Georgia law reference (scraped)", "",
             "Generated by `scrape_georgia_law.py`. Source text is copied from the pages listed; always check the "
             "official Code before relying on it.", ""]
    for r in results:
        title = ("O.C.G.A. " + r["id"] + ": " + r["name"]) if r["kind"] == "statute" else r["name"]
        lines += ["## " + title, "",
                  "- Source: " + r["url"], "- Retrieved: " + r["retrieved"], "- Status: " + r.get("status", "")]
        if "error" in r:
            lines += ["- Error: " + r["error"], ""]
            continue
        lines += ["- SHA-256: `" + r["sha256"] + "`", ""]
        lines += [t + "\n" for t in r["text"]]
    (OUTPUT / "georgia_law.md").write_text("\n".join(lines), encoding="utf-8")


# ----------------------------------------------------------------------------------------------------------------------
# Checking the game's case files against the scraped law
# ----------------------------------------------------------------------------------------------------------------------
CITATION = re.compile(r"O\.C\.G\.A\.\s*(\d+-\d+-\d+)(?:\((\w)\))?")


def content_words(text):
    return {w for w in re.findall(r"[a-z]+", text.lower()) if len(w) > 2 and w not in STOPWORDS}


def stem(w):
    for suffix in ("ing", "ed", "es", "s"):
        if w.endswith(suffix) and len(w) - len(suffix) >= 4:
            return w[: -len(suffix)]
    return w


def stems(text):
    return {stem(w) for w in content_words(text)}


def load_cases():
    """[(title, text)] for each case in CourtCases.cs (read only)."""
    source = CASES_FILE.read_text(encoding="utf-8")
    cases = []
    for block in source.split("new CourtCase")[1:]:
        m = re.search(r'Title\s*=\s*"([^"]+)"', block)
        cases.append((m.group(1) if m else "(untitled)", block))
    return cases


def sentences(text):
    text = text.replace('@"', " ").replace('",', " ").replace("\\n", " ")
    text = text.replace("O.C.G.A.", "OCGA_CITE")          # don't split sentences inside the abbreviation
    return [clean(s).replace("OCGA_CITE", "O.C.G.A.") for s in re.split(r"(?<=[.!?])\s+", text) if s.strip()]


def check_cases(results):
    statutes = {r["id"]: r for r in results if r["kind"] == "statute" and "error" not in r}
    lines = ["# Case files vs. scraped Georgia law", "",
             "Every O.C.G.A. citation in `Assets/Scripts/CourtCases.cs`, matched to the scraped statute.",
             "**Supported** is how much of the case file's legal wording also appears in the statute; a low score "
             "means the case file says something the statute text does not, so read it carefully.", ""]
    problems = 0
    for title, text in load_cases():
        found = sorted({(m.group(1), m.group(2) or "") for m in CITATION.finditer(text)})
        if not found:
            continue
        lines += ["## " + title, ""]
        for section, letter in found:
            cite = "O.C.G.A. " + section + ("(" + letter + ")" if letter else "")
            law = statutes.get(section)
            if law is None:
                lines += ["### " + cite, "", "Not scraped, so it can't be checked. Add it to `STATUTES`.", ""]
                problems += 1
                continue
            official = subsection(law["text"], letter) if letter else " ".join(law["text"])
            if official is None:
                lines += ["### " + cite, "", "**Problem:** the statute has no subsection (" + letter + ").", ""]
                problems += 1
                continue
            # The case-file sentence that best matches the statute is the case's statement of the law.
            law_stems = stems(official)
            best = max(sentences(text), key=lambda s: len(stems(s) & law_stems))
            case_stems = stems(best)
            supported = len(case_stems & law_stems) / max(1, len(case_stems))
            verdict = "OK" if supported >= 0.6 else "REVIEW"
            if verdict != "OK":
                problems += 1
            lines += ["### " + cite + ": " + verdict + " (supported " + format(supported, ".0%") + ")", "",
                      "**Case file says:** " + best, "",
                      "**Statute says:** " + official, "",
                      "Source: " + law["url"] + " (retrieved " + law["retrieved"] + ")", ""]
    summary = "All citations checked: no problems." if problems == 0 else str(problems) + " item(s) need review."
    lines.insert(4, "**Result:** " + summary + "\n")
    OUTPUT.mkdir(exist_ok=True)
    (OUTPUT / "law_check.md").write_text("\n".join(lines), encoding="utf-8")
    return summary


# ----------------------------------------------------------------------------------------------------------------------
def main():
    ap = argparse.ArgumentParser(description="Scrape Georgia child-welfare law and check the game's case files.")
    ap.add_argument("--check-only", action="store_true", help="skip scraping; re-check using the last scrape")
    args = ap.parse_args()

    ref = OUTPUT / "georgia_law.json"
    previous = json.loads(ref.read_text(encoding="utf-8")) if ref.exists() else []

    if args.check_only:
        if not previous:
            sys.exit("No previous scrape found. Run without --check-only first.")
        results = previous
    else:
        print("Scraping Georgia law (polite: obeys robots.txt, " + str(DELAY_SECONDS) + " s between requests)")
        results = scrape()
        compare_with_previous(results, previous)
        write_reference(results)
        for r in results:
            print("  " + r["id"] + ": " + r["status"])
        print("Saved output/georgia_law.json and output/georgia_law.md")

    print("Checking the case files ... " + check_cases(results))
    print("Saved output/law_check.md")


if __name__ == "__main__":
    main()
