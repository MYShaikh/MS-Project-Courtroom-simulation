# Georgia Law Scraper

A stand-alone Python tool that scrapes the Georgia child-welfare law the courtroom cases rely on, and checks the game's
case files against it.

**It does not affect the game.** Unity only reads `Assets/` and `Packages/`, so this folder is never imported, built or
run by the game, and the game never calls it. It reads `Assets/Scripts/CourtCases.cs` but never changes it.

## What it does

1. Scrapes the current text of:
   - O.C.G.A. 16-5-70, Cruelty to children (used by *The Parking Lot* and *The Missed Prescription*)
   - O.C.G.A. 16-5-60, Reckless conduct (used by *The Night Shift*)
   - O.C.G.A. 15-11-2, Juvenile Code definitions, including "neglect"
   - O.C.G.A. 19-7-5, Reporting of child abuse
   - the Georgia DFCS *Child Abuse & Neglect* page
2. Saves it with the source address, date retrieved and a SHA-256 fingerprint: `output/georgia_law.json` and
   `output/georgia_law.md`.
3. Compares each source with the previous run and reports `CHANGED since last run` when the law or guidance changes.
4. Finds every O.C.G.A. citation in the case files, matches it to the scraped subsection, and writes
   `output/law_check.md`: the case file's wording next to the statute's wording, with a score for how much of the case
   file's wording the statute supports (`REVIEW` below 60%).

The scraper is polite: it obeys each site's `robots.txt` and waits 2 seconds between requests. Statutes come from
FindLaw's copy of the Georgia Code (Justia blocks automated access, so it is not used).

## Run it

```
cd Tools/LawScraper
pip install -r requirements.txt
python scrape_georgia_law.py              # scrape, then check the case files
python scrape_georgia_law.py --check-only # re-check the case files using the last scrape (no internet)
```

Run it after editing a case or every few months to catch changes in the law. If a site changes its layout, that
source shows `FAILED` and the rest still run.
