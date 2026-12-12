using System.Reflection;
using System.Text.Json;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ancients;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Events;
using NightMustStay.Core.Models.Characters;
using NightMustStay.Core.Patches;

internal static class WylderDialogueRegression
{
    private static Dictionary<string, string> _table = new();

    public static void Run(bool architectOnly = false)
    {
        var fixture = new Harmony("NightMustStay.Wylder.AncientDialogue.Regression");
        fixture.Patch(AccessTools.Method(typeof(LocString), nameof(LocString.Exists), new[] { typeof(string), typeof(string) }),
            prefix: new HarmonyMethod(typeof(WylderDialogueRegression), nameof(Exists)));
        fixture.Patch(AccessTools.Method(typeof(LocString), nameof(LocString.GetRawText)),
            prefix: new HarmonyMethod(typeof(WylderDialogueRegression), nameof(Raw)));
        int checks = 0;
        try
        {
            var inject = AccessTools.Method(typeof(ModelDb), "Inject")!;
            foreach (Type type in new[] { typeof(Ironclad), typeof(Silent), typeof(Defect), typeof(Necrobinder), typeof(Regent) })
                if (!ModelDb.Contains(type))
                    inject.Invoke(null, new object[] { type });

            foreach (string locale in new[] { "zhs", "eng", "jpn", "kor" })
            {
                if (architectOnly)
                {
                    _table = JsonSerializer.Deserialize<Dictionary<string, string>>(
                        File.ReadAllText($"NightMustStay/localization/{locale}/ancients.json"))!;
                    var set = NewSet();
                    var register = AccessTools.Method(typeof(GuardianArchitectDialoguePatch), "EnsureCharacterDialogues")!;
                    foreach (var name in new[] { "GUARDIAN", "IRONEYE", "REVENANT", "DUCHESS", "WYLDER" })
                    {
                        register.Invoke(null, new object[] { set, name });
                        var id = new ModelId(ModelDb.GetCategory(typeof(CharacterModel)), name);
                        for (int visit = 0; visit <= 12; visit++)
                        {
                            var choices = set.GetValidDialogues(id, visit, visit + 1, false).ToArray();
                            if (choices.Length == 0) throw new Exception($"{locale}/{name}: empty Architect visit {visit}");
                            foreach (var choice in choices) Read(choice);
                            checks++;
                        }
                    }
                    continue;
                }
                using (var characters = JsonDocument.Parse(File.ReadAllText($"NightMustStay/localization/{locale}/characters.json")))
                {
                    foreach (string state in new[] { "alive", "dead" })
                    {
                        string key = $"WYLDER.banter.{state}.endTurnPing";
                        if (!characters.RootElement.TryGetProperty(key, out var value) || string.IsNullOrWhiteSpace(value.GetString()))
                            throw new Exception($"{locale}: Missing Wylder end-turn banter: {key}");
                    }
                }
                _table = new();
                foreach (string path in new[] { $"D:/STS2/localization/{locale}/ancients.json", $"NightMustStay/localization/{locale}/ancients.json" })
                {
                    using var json = JsonDocument.Parse(File.ReadAllText(path));
                    foreach (var entry in json.RootElement.EnumerateObject())
                        _table[entry.Name] = entry.Value.GetString()!;
                }
                foreach (Type type in new[] { typeof(Neow), typeof(Darv), typeof(Nonupeipe), typeof(Orobas),
                    typeof(Pael), typeof(Tanx), typeof(Tezcatara), typeof(Vakuu) })
                {
                    if (!ModelDb.Contains(type))
                        typeof(ModelDb).GetMethod("Inject", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(null, new object[] { type });
                    var ancient = ModelDb.GetById<AncientEventModel>(ModelDb.GetId(type));
                    var set = type == typeof(Vakuu) ? ancient.DialogueSet : NewSet();
                    // Call the actual runtime postfix, not a hand-written copy
                    // of the dialogue lengths, speaker rules or repeating logic.
                    GuardianAncientDialoguePatch.AddGuardianDialogue(ancient, set);
                    Check(set, ancient.Id.Entry, locale, ref checks);
                    if (type == typeof(Vakuu))
                    {
                        foreach (string character in new[] { "GUARDIAN", "IRONEYE", "REVENANT", "DUCHESS", "WYLDER" })
                        {
                            var characterId = new ModelId(ModelDb.GetCategory(typeof(CharacterModel)), character);
                            for (int visit = 0; visit <= 12; visit++)
                            {
                                var dialogues = set.GetValidDialogues(characterId, visit, visit + 1, true).ToArray();
                                if (dialogues.Length == 0)
                                    throw new Exception($"{locale}/VAKUU/{character}: no dialogue at visit {visit}.");
                                foreach (var dialogue in dialogues)
                                    Read(dialogue);
                            }
                        }
                        Read(set.FirstVisitEverDialogue!);
                    }
                    if (type == typeof(Neow))
                    {
                        if (set.CharacterDialogues["WYLDER"][0].Lines[0].Speaker != AncientDialogueSpeaker.Ancient)
                            throw new Exception("Neow's first Wylder line must belong to Neow, not the character fallback.");
                        // Prove the fixture rejects the exact startup failure,
                        // including missing Next, rather than accepting raw keys.
                        foreach (string key in new[] { "NEOW.talk.WYLDER.0-0.ancient", "NEOW.talk.WYLDER.0-0.next" })
                        {
                            string value = _table[key];
                            _table.Remove(key);
                            bool caught = false;
                            try { set.PopulateLocKeys("NEOW"); Read(set.CharacterDialogues["WYLDER"][0]); }
                            catch (InvalidOperationException) { caught = true; }
                            finally { _table[key] = value; set.PopulateLocKeys("NEOW"); }
                            if (!caught) throw new Exception("Missing Ancient key was silently accepted: " + key);
                        }
                    }
                    // The native PopulateLocKeys mutates lines. Roles must not
                    // share dialogue instances or later keys overwrite Wylder's.
                    if (ReferenceEquals(set.CharacterDialogues["WYLDER"][0], set.CharacterDialogues["GUARDIAN"][0]))
                        throw new Exception("Characters share mutable Ancient dialogues.");
                }
                var architect = NewSet();
                AccessTools.Method(typeof(GuardianArchitectDialoguePatch), "EnsureCharacterDialogues")!
                    .Invoke(null, new object[] { architect, "WYLDER" });
                Check(architect, "THE_ARCHITECT", locale, ref checks);
            }
            if (architectOnly)
            {
                Console.WriteLine($"PASS: {checks} Architect dialogue selections across five characters and four locales.");
                return;
            }
            Console.WriteLine($"PASS: {checks} Wylder Ancient dialogue lines, end-turn banter, and Vakuu dialogue selection for all five Nightfarers in four locales.");
        }
        finally { fixture.UnpatchAll(fixture.Id); _table.Clear(); }
    }

    private static AncientDialogueSet NewSet() => new()
    {
        FirstVisitEverDialogue = null,
        CharacterDialogues = new Dictionary<string, IReadOnlyList<AncientDialogue>>(),
        AgnosticDialogues = Array.Empty<AncientDialogue>(),
    };

    private static void Check(AncientDialogueSet set, string ancient, string locale, ref int checks)
    {
        foreach (var dialogue in set.CharacterDialogues["WYLDER"])
        {
            Read(dialogue);
            foreach (var line in dialogue.Lines)
            {
                if (!line.LineText!.LocEntryKey.StartsWith(ancient + ".talk.WYLDER."))
                    throw new Exception($"{locale}: Wrong character/ancient key: {line.LineText.LocEntryKey}");
                checks++;
            }
        }
        for (int visit = 0; visit <= 12; visit++)
            if (!set.GetValidDialogues(ModelDb.Character<Wylder>().Id, visit, Math.Max(1, visit), false).Any())
                throw new Exception($"{locale}/{ancient}: Empty dialogue pool at visit {visit}");
    }

    private static void Read(AncientDialogue dialogue)
    {
        for (int i = 0; i < dialogue.Lines.Count; i++)
        {
            var line = dialogue.Lines[i];
            _ = line.LineText!.GetRawText();
            if (i < dialogue.Lines.Count - 1)
            {
                if (line.NextButtonText == null) throw new InvalidOperationException("Missing Next LocString");
                _ = line.NextButtonText.GetRawText();
            }
        }
    }

    public static bool Exists(string table, string key, ref bool __result)
    {
        if (table != "ancients") return true;
        __result = _table.ContainsKey(key);
        return false;
    }

    public static bool Raw(LocString __instance, ref string __result)
    {
        if (__instance.LocTable != "ancients") return true;
        if (!_table.TryGetValue(__instance.LocEntryKey, out string? text) || string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("Missing Ancient dialogue: " + __instance.LocEntryKey);
        __result = text;
        return false;
    }
}
