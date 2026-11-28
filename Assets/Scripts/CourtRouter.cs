using System.Text.RegularExpressions;

// Decides, with fixed rules (no AI involved), who a spoken line is meant for: the judge or Susan. You are the
// PROSECUTOR and Susan is the DEFENSE attorney. The same text always gives the same answer. The rules, in order:
//   1. A name or title in the first few words decides:  "Your Honor, ..." / "Judge ..." / "Samantha, ..."  -> judge
//                                                         "Susan, ..." / "Defense counsel, ..."             -> Susan
//   2. "Objection" and court requests ("may it please the court", "approach the bench", "I move to strike",
//      "permission to...", "mistrial", "sidebar") always go to the judge.
//   3. If both a judge word and a Susan word appear, whichever comes first wins.
//   4. A judge word anywhere -> judge. A Susan word anywhere -> Susan.
//   5. No name at all: if the judge has just spoken to you (she has the floor), the line is your answer to her -> judge.
//   6. Otherwise -> Susan (she is the one you are in conversation with).
public static class CourtRouter
{
    public enum Addressee { Susan, Judge }

    // Speech recognition often mishears names, so a few spellings are accepted.
    private static readonly Regex JudgeWord = new Regex(
        @"\b(your\s+hono[u]?rs?|yo\s+hono[u]?r|hono[u]?rable|hono[u]?r|judge|samantha|samanta|the\s+court|the\s+bench|bench)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SusanWord = new Regex(
        @"\b(susan|susanne|suzan\w*|suzanne|defen[cs]e\s+(counsel|attorney|lawyer)|counsel\s+for\s+the\s+defen[cs]e|opposing\s+counsel|ms\.?\s+susan|miss\s+susan)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex CourtRequest = new Regex(
        @"\b(objection|object\s+to|i\s+object|may\s+it\s+please|approach\s+the|permission\s+to|request\s+permission|i\s+move\s+to|motion\s+to|move\s+to\s+strike|strike\s+that|strike\s+the|mistrial|side\s*bar|recess|ask\s+the\s+court|request\s+a\s+(ruling|recess|continuance))\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static Addressee Classify(string text, bool judgeHasFloor, out string reason)
    {
        text = (text ?? "").Trim();

        // Position of the first judge word and the first Susan word.
        Match j = JudgeWord.Match(text);
        Match s = SusanWord.Match(text);
        int firstWordsLimit = 28;   // roughly the first five words

        // 1. A name or title at the very start decides.
        if (j.Success && j.Index < firstWordsLimit && (!s.Success || j.Index < s.Index))
        {
            reason = "you addressed the judge at the start (\"" + j.Value + "\")";
            return Addressee.Judge;
        }

        // 2. Objections and court requests belong to the judge, even when Susan is named ("Objection, Susan is lying").
        Match c = CourtRequest.Match(text);
        if (c.Success)
        {
            reason = "court request (\"" + c.Value + "\")";
            return Addressee.Judge;
        }

        // Susan named at the start.
        if (s.Success && s.Index < firstWordsLimit && (!j.Success || s.Index < j.Index))
        {
            reason = "you addressed Susan at the start (\"" + s.Value + "\")";
            return Addressee.Susan;
        }

        // 3 and 4. Names anywhere in the sentence.
        if (j.Success && s.Success)
        {
            if (j.Index < s.Index) { reason = "judge word comes first (\"" + j.Value + "\")"; return Addressee.Judge; }
            reason = "Susan word comes first (\"" + s.Value + "\")";
            return Addressee.Susan;
        }
        if (j.Success) { reason = "judge word (\"" + j.Value + "\")"; return Addressee.Judge; }
        if (s.Success) { reason = "Susan word (\"" + s.Value + "\")"; return Addressee.Susan; }

        // 5. Answering the judge.
        if (judgeHasFloor)
        {
            reason = "no name, and the judge has just spoken to you";
            return Addressee.Judge;
        }

        // 6. Default.
        reason = "no name, default is Susan";
        return Addressee.Susan;
    }
}
