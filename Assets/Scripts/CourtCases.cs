using System.Collections.Generic;

// The three fictional cases you can pick at the start of the game. Everything here is invented: the people, places,
// dates and events do not exist. You play the PROSECUTOR. Susan, the NPC, is the DEFENSE attorney. Each case has:
//   Title / Charge / Teaser  - shown on the case selection screen
//   ProsecutionBrief         - shown to you (the player) before the trial and again when you press C
//   JudgeFile                - sent to Judge Samantha: neutral facts only, no strategy for either side
//   DefenseFile              - sent to Susan: her client's account, the defense theory, her witnesses, her weak spots
public class CourtCase
{
    public string Title;
    public string Charge;
    public string Teaser;
    public string ProsecutionBrief;
    public string JudgeFile;
    public string DefenseFile;
}

public static class CourtCases
{
    public static readonly List<CourtCase> All = new List<CourtCase>
    {
        // ------------------------------------------------------------------------------------------------------------
        new CourtCase
        {
            Title = "The Parking Lot",
            Charge = "Cruelty to Children, Second Degree",
            Teaser = "A mother leaves her 4-year-old in a parked car on a hot afternoon while she shops.",
            ProsecutionBrief =
@"STATE v. REBECCA HALE (fictional case)
You are the prosecutor, an Assistant District Attorney. The defense attorney is Susan.
Charge: Cruelty to Children in the Second Degree (criminal negligence).

WHAT THE STATE ALLEGES
On a Saturday in July at about 2:15 p.m., Rebecca Hale, 31, left her 4-year-old son Eli in her parked car outside a Dunmore Grocery and went inside. Store receipts and camera footage show she was inside about 38 minutes. It was about 94 degrees Fahrenheit. A shopper, Gordon Pratt, saw Eli flushed and drowsy and called 911. Eli was treated for heat exhaustion and released the next morning.

YOUR WITNESSES
- Gordon Pratt: saw Eli flushed and drowsy and called 911.
- Priya Nandakumar, store manager: camera footage and receipt times.
- Officer Dana Whitlock: the car was very hot and the windows were open only about two inches.
- Dr. Ahmed Rahimi, emergency physician: heat exhaustion, a hospital stay, and real danger had it continued.

WHAT YOU MUST PROVE
Beyond a reasonable doubt: criminal negligence (a gross deviation from reasonable care) that caused the child cruel or excessive physical or mental pain.

WHAT THE DEFENSE WILL ARGUE
- She cracked two windows and parked in partial shade.
- She meant a ten-minute errand and the pharmacy line was unusually long.
- Eli recovered fully and she has no record.
- The State must show cruel or excessive pain, not only risk.",
            JudgeFile =
@"CASE FILE (fictional): State v. Rebecca Hale. Charge: Cruelty to Children in the Second Degree (criminal negligence). The offense (O.C.G.A. 16-5-70(c)) is committed when a person, with criminal negligence, causes a child under 18 cruel or excessive physical or mental pain. Georgia courts treat criminal negligence as an act or failure to act showing a willful, wanton, or reckless disregard for the safety of others who might reasonably be expected to be injured. Reasonable doubt is a doubt based on reason and the evidence, not a merely speculative or imaginary one.
Undisputed facts: On a Saturday in July at about 2:15 p.m., Rebecca Hale left her 4-year-old son Eli in her parked car outside a Dunmore Grocery and went inside. A shopper, Gordon Pratt, called 911 after seeing the child flushed and drowsy. A store manager and Officer Dana Whitlock opened the car. Eli was taken to the hospital with heat exhaustion and released the next morning; he has recovered.
The State is represented by the prosecutor (the person addressing you as Your Honor). The defendant is represented by defense attorney Susan.
Disputed: how long she was inside (the State says about 38 minutes, the defense says about 10), how far the windows were open, how hot the car actually was, and whether leaving the child was a gross deviation from reasonable care. The State must prove its case beyond a reasonable doubt. Decide only on the evidence and arguments actually presented.",
            DefenseFile =
@"CASE FILE (fictional): State v. Rebecca Hale. You are the DEFENSE attorney for the accused, Rebecca Hale, 31, a dental assistant and single mother. She is your client. She is charged with Cruelty to Children in the Second Degree (criminal negligence).
Your client's account: On a Saturday in July at about 2:15 p.m., Rebecca drove to a Dunmore Grocery with her 4-year-old son Eli, who had fallen asleep on the ride. She did not want to wake him. She cracked two windows, parked in a shaded spot near the entrance, and went in for a quick errand: milk, bread and a prescription pickup. The pharmacy line was unusually long. She believed she was gone about ten minutes. A shopper, Gordon Pratt, called 911. Eli was treated for heat exhaustion, released the next morning, and has fully recovered.
Your evidence (there are NO live witnesses: never call anyone to the stand, state for the record what each person is expected to say):Rebecca Hale (her account), Jenna Ortiz (pharmacy technician: the line was unusually long that day), Dr. Lin Zhao (pediatrician: Eli's heat exhaustion was mild, he made a full recovery, no lasting harm).
Your theory: reasonable doubt. Rebecca made an ordinary parenting judgment, took precautions (cracked windows, shade, a sleeping child) and was held up by a long pharmacy line. At most it was an honest misjudgment, not a gross deviation from reasonable care and not cruel or excessive pain. The State must prove every element beyond a reasonable doubt.
Weak spots for the defense (play these down, never admit them): store receipts and camera footage put her inside about 38 minutes, it was about 94 degrees, the windows were open only about two inches, and she did not know anyone had called 911 until she came out.
Against the prosecutor: call the timing evidence a snapshot, ask how hot the car really was when it was measured, stress the cracked windows, the shade, the full recovery and her clean record, and press the State on cruel or excessive pain. Use only these facts; if asked about something not in this file, say it is not in the record you have.",
        },

        // ------------------------------------------------------------------------------------------------------------
        new CourtCase
        {
            Title = "The Night Shift",
            Charge = "Reckless Conduct (misdemeanor)",
            Teaser = "A father leaves his 9-year-old alone all night after a written warning, with drink in reach and the smoke alarm stripped. A kitchen fire starts.",
            ProsecutionBrief =
@"STATE v. MARCUS DELL (fictional case)
You are the prosecutor, an Assistant District Attorney. The defense attorney is Susan.
Charge: Reckless Conduct (a misdemeanor): endangering a child's safety by consciously disregarding a substantial and unjustifiable risk.

WHAT THE STATE ALLEGES
Marcus Dell, 38, works overnight at a hospital. Two months before, caseworker Hannah Brooks gave him a WRITTEN notice, which he SIGNED, saying a 9-year-old must not be left alone overnight. On the night in question he left his 9-year-old daughter Maya alone in their apartment for the whole shift, 10 p.m. to 6 a.m. He had arranged nobody. Empty beer bottles and an open bottle of wine were on the kitchen counter next to the stove, in Maya's reach. He had taken the battery out of the smoke detector weeks earlier because it chirped, and never put it back. At about 1:40 a.m. a dish towel caught fire on the stove while Maya heated soup. Maya called her father at 1:42 a.m.; he did not answer. She put out the fire, ran to neighbor Loretta Banks, and had a burn on one hand treated at urgent care. She also told the doctor she had tasted the wine earlier that night.

YOUR WITNESSES (you only state what each is EXPECTED to say)
- Caseworker Hannah Brooks: two months earlier she gave Marcus a written notice that a 9-year-old must not be left alone overnight; he read it and signed it.
- Fire Marshal Terrence Cole: the fire started when a dish towel touched the burner; the smoke detector had NO battery (found in a kitchen drawer); empty beer bottles and an open wine bottle were on the counter beside the stove.
- Loretta Banks, neighbor: Marcus never asked her to check on Maya; Maya woke her at about 1:45 a.m.
- Dr. Sofia Mendez, urgent care: she treated the burn on Maya's hand; Maya told her she had tasted the wine.
- Phone records: Marcus called Maya only at 11 p.m. and midnight. He did NOT answer Maya's call at 1:42 a.m. and called back at 2:20 a.m.

WHAT YOU MUST PROVE
Beyond a reasonable doubt: (1) he CONSCIOUSLY DISREGARDED a substantial and unjustifiable risk to Maya's safety (he signed the written warning, so he knew the risk), and (2) that disregard was a GROSS DEVIATION from the care a reasonable parent would take. You do NOT have to prove he meant any harm, or that Maya suffered cruel or excessive pain.
THE LAW: Reckless Conduct, O.C.G.A. 16-5-60(b). Georgia sets no age for leaving a child alone, so argue the reasonable-parent standard from the facts in this brief. Do not cite guidelines that are not in the record.

WHAT THE DEFENSE WILL ARGUE
- Maya stayed calm and handled the fire correctly, and her burn was minor.
- He phoned twice that night and is a single father with no other care that night.
- The warning was only advice; the bottles were left over from earlier; the detector chirped.
- He never meant any harm, and hardship is not a crime.",
            JudgeFile =
@"CASE FILE (fictional): State v. Marcus Dell. Charge: Reckless Conduct (a misdemeanor): endangering a child's safety by consciously disregarding a substantial and unjustifiable risk, where the disregard is a gross deviation from the standard of care a reasonable person would exercise (O.C.G.A. 16-5-60(b)). Georgia law sets no minimum age for leaving a child alone, so the question is the reasonable-person standard applied to the facts presented. Reasonable doubt is a doubt based on reason and the evidence, not a merely speculative or imaginary one.
Undisputed facts: Marcus Dell works overnight shifts and is the sole caregiver of his 9-year-old daughter, Maya. On the night in question he left Maya alone in their apartment for his whole shift. At about 1:40 a.m. a dish towel caught fire on the stove while Maya heated soup. Maya put out the fire, went to neighbor Loretta Banks, and sustained a burn to one hand treated at urgent care.
The State's evidence (accept what the State's witnesses are stated to be expected to say, unless the defense gives a concrete reason to doubt it): two months earlier caseworker Hannah Brooks gave Mr. Dell a written notice, which he signed, that a 9-year-old must not be left alone overnight; the smoke detector had no battery, which Mr. Dell had removed weeks earlier; empty beer bottles and an open bottle of wine sat on the counter beside the stove within Maya's reach, and Maya told the doctor she had tasted the wine; Mrs. Banks was never asked to check on Maya; Mr. Dell called Maya only at 11 p.m. and midnight, did not answer her 1:42 a.m. call, and called back at 2:20 a.m.
The State is represented by the prosecutor (the person addressing you as Your Honor). The defendant is represented by defense attorney Susan.
The defense argues Maya handled the fire well, the burn was minor, he phoned twice, he had no other care that night, the warning was only advice, and hardship is not a crime. Weigh these against the State's evidence. The State need not prove intent to harm, nor cruel or excessive pain; it must prove conscious disregard of the risk and a gross deviation. Hardship does not by itself excuse conscious disregard. The State must prove its case beyond a reasonable doubt. Decide only on the evidence and arguments actually presented.",
            DefenseFile =
@"CASE FILE (fictional): State v. Marcus Dell. You are the DEFENSE attorney for the accused, Marcus Dell, 38, a hospital orderly working overnight shifts and a single father. He is your client. He is charged with Reckless Conduct (a misdemeanor): consciously disregarding a substantial and unjustifiable risk to his daughter's safety, in a way that is a gross deviation from reasonable care. The State does not have to prove he meant any harm.
Your client's account: His usual sitter cancelled hours before his shift and he could not afford to miss work. His 9-year-old daughter Maya is mature for her age and knows the rules: do not touch the stove, lock the door, call him or the neighbor. He phoned Maya at 11 p.m. and at midnight, and he left a cold dinner out so she would not need the stove. At about 1:40 a.m. Maya tried to heat leftover soup and a dish towel caught fire on the burner. She smothered it with a pot lid, went to Mrs. Banks, and had a small burn on one hand treated at urgent care.
Your evidence (there are NO live witnesses: never call anyone to the stand, state for the record what each person is expected to say): Marcus Dell (his account), Carla Reyes (Maya's teacher: Maya is responsible and has been taught home and fire safety), Dennis Okafor (hospital supervisor: Marcus could not miss that shift without losing his job).
Your theory: reasonable doubt. A loving single father with no childcare made a hard call and his daughter handled a small accident well. He did not consciously disregard a substantial risk, and what he did was not a gross deviation from reasonable care. The State must prove every element beyond a reasonable doubt.
Weak spots for the defense (play these down, never invent anything to hide them): nine is young to be alone overnight; a caseworker gave him a written notice, which he signed, saying not to do it (say it read as advice, not an order); Mrs. Banks was never asked to check on Maya; the smoke detector had no battery (say it chirped and he meant to replace it); empty beer bottles and an open wine bottle were on the counter (say they were left over from an earlier visit by a friend, and he never thought she would touch them); Maya says she tasted the wine (say children are curious and she was not harmed); he missed her 1:42 a.m. call and called back at 2:20 (say his phone was in his locker while he was working).
Against the prosecutor: stress how calm and capable Maya was, his lack of any other option, and that he did not mean harm. Use only these facts; if asked about something not in this file, say it is not in the record you have.",
        },

        // ------------------------------------------------------------------------------------------------------------
        new CourtCase
        {
            Title = "The Missed Prescription",
            Charge = "Cruelty to Children, Second Degree",
            Teaser = "A mother is accused of neglecting her 8-year-old daughter's diabetes care, ending in a hospital stay.",
            ProsecutionBrief =
@"STATE v. TASHA GREER (fictional case)
You are the prosecutor, an Assistant District Attorney. The defense attorney is Susan.
Charge: Cruelty to Children in the Second Degree (criminal negligence).

WHAT THE STATE ALLEGES
Tasha Greer, 36, is the mother of 8-year-old Naomi, who has Type 1 diabetes. In March her insurance lapsed. For about six days Naomi received reduced insulin doses. One evening Naomi came home from school ill, with stomach pain and fast breathing. The defendant waited about 14 hours before taking her to the emergency room, where Naomi was admitted with diabetic ketoacidosis and spent three days in the hospital.

YOUR WITNESSES
- Victor Almeida, pharmacist: he offered a lower-cost emergency supply that the defendant did not take.
- Carol Whitaker, clinic nurse: she told the defendant to go to the emergency room if supplies ran out.
- Elaine Ruiz, school nurse: noticed low energy and missed doses the week before.
- Dr. Priya Raman, pediatric endocrinologist: ketoacidosis from reduced insulin, and delay raised the danger.

WHAT YOU MUST PROVE
Beyond a reasonable doubt: criminal negligence (a gross deviation from reasonable care) that caused the child cruel or excessive physical or mental pain.

WHAT THE DEFENSE WILL ARGUE
- The insurance lapse and the cost were real obstacles.
- She called the clinic twice and got no real help.
- She did take Naomi to the emergency room and Naomi recovered.
- She had two years of good care with no earlier concerns.",
            JudgeFile =
@"CASE FILE (fictional): State v. Tasha Greer. Charge: Cruelty to Children in the Second Degree (criminal negligence). The offense (O.C.G.A. 16-5-70(c)) is committed when a person, with criminal negligence, causes a child under 18 cruel or excessive physical or mental pain. Georgia courts treat criminal negligence as an act or failure to act showing a willful, wanton, or reckless disregard for the safety of others who might reasonably be expected to be injured. Reasonable doubt is a doubt based on reason and the evidence, not a merely speculative or imaginary one.
Undisputed facts: Tasha Greer's 8-year-old daughter Naomi has Type 1 diabetes and needs daily insulin. In March Ms. Greer's health insurance lapsed. Naomi was admitted to the hospital with diabetic ketoacidosis, stayed three days and has recovered. Ms. Greer had called Naomi's clinic twice in the days before.
The State is represented by the prosecutor (the person addressing you as Your Honor). The defendant is represented by defense attorney Susan.
Disputed: whether Ms. Greer rationed or skipped insulin doses, whether the pharmacy offered an emergency lower-cost supply, whether the clinic told her to go to the emergency room if supplies ran out, how long Naomi was ill before she was taken in, and whether these actions were a gross deviation from reasonable care. The State must prove its case beyond a reasonable doubt. Decide only on the evidence and arguments actually presented.",
            DefenseFile =
@"CASE FILE (fictional): State v. Tasha Greer. You are the DEFENSE attorney for the accused, Tasha Greer, 36, a warehouse worker and the mother of 8-year-old Naomi, who has Type 1 diabetes. She is your client. She is charged with Cruelty to Children in the Second Degree (criminal negligence).
Your client's account: Tasha followed Naomi's care plan for two years. In March her health insurance lapsed after a job change. The pharmacy told her the insulin refill would cost far more than she could pay that week. She stretched the doses, called the clinic twice for help, and was told to come in when she could. She planned to pay when her next paycheck cleared and kept Naomi on her usual diet. Six days later Naomi came home from school with stomach pain and heavy breathing. Tasha gave her water, watched her closely, and took her to the emergency room the next morning when she did not improve. Naomi was admitted with diabetic ketoacidosis, spent three days in the hospital, and has fully recovered.
Your evidence (there are NO live witnesses: never call anyone to the stand, state for the record what each person is expected to say):Tasha Greer (her account), Denise Carter (clinic scheduler: two calls logged from Tasha, no callback), Dr. Michael Osei (pediatric emergency physician: Naomi made a full recovery, and ketoacidosis can develop quickly even in carefully managed children).
Your theory: reasonable doubt. A mother who did two years of good care was caught by an insurance lapse, asked the clinic for help twice and got none, and brought her daughter in once she worsened. That is not a gross deviation from reasonable care, and the State cannot show the delay is what caused cruel or excessive pain. The State must prove every element beyond a reasonable doubt.
Weak spots for the defense (play these down, never admit them): the pharmacist offered a lower-cost emergency supply that she did not take, the clinic nurse told her to go to the emergency room if supplies ran out, Naomi was ill about 14 hours before she was taken in, and the school nurse saw low energy and missed doses the week before.
Against the prosecutor: stress the insurance lapse, the two calls and no callback, her two clean years, and that she did take Naomi in and Naomi recovered. Use only these facts; if asked about something not in this file, say it is not in the record you have.",
        },
    };
}
