using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ancients;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;
using NightMustStay.Core.Models.Characters;

namespace NightMustStay.Core.Patches
{
    [HarmonyPatch(typeof(TheArchitect), "LoadDialogue")]
    public static class GuardianArchitectDialoguePatch
    {
        public static void Prefix(TheArchitect __instance)
        {
            if (__instance.Owner?.Character is not Guardian
                && __instance.Owner?.Character is not Ironeye
                && __instance.Owner?.Character is not Revenant
                && __instance.Owner?.Character is not Duchess
                && __instance.Owner?.Character is not Wylder)
                return;

            ModelId characterId = __instance.Owner.Character.Id;
            EnsureCharacterDialogues(__instance.DialogueSet, characterId.Entry);
            // Let the game select the dialogue using its own mode-specific win totals.
        }

        private static void EnsureCharacterDialogues(AncientDialogueSet dialogueSet, string characterKey)
        {
            if (!dialogueSet.CharacterDialogues.ContainsKey(characterKey))
            {
                dialogueSet.CharacterDialogues[characterKey] = new AncientDialogue[]
                {
                    new AncientDialogue(string.Empty, string.Empty)
                    {
                        VisitIndex = 0,
                        EndAttackers = ArchitectAttackers.Both
                    },
                    new AncientDialogue(string.Empty, string.Empty, string.Empty)
                    {
                        VisitIndex = 1,
                        EndAttackers = ArchitectAttackers.Both
                    },
                    new AncientDialogue(string.Empty, string.Empty, string.Empty)
                    {
                        VisitIndex = 2,
                        EndAttackers = ArchitectAttackers.Both
                    },
                    new AncientDialogue(string.Empty, string.Empty)
                    {
                        VisitIndex = 3,
                        EndAttackers = ArchitectAttackers.Both
                    }
                };
            }

            // The Architect may also be initialized before mod localization.
            dialogueSet.PopulateLocKeys("THE_ARCHITECT");
        }
    }
}
