using System;
using System.Linq;
using UnityEngine;

namespace FrankRetarget.Editor
{
    public static partial class BomRageSetup
    {
        static CombatTripletData UltimateMove(CharacterCombat fighter)
        {
            var template = fighter.heavyCombatMoves.Single(m => m.moveName == "Heavy_Eragon_Standing");
            var move = JsonUtility.FromJson<CombatTripletData>(JsonUtility.ToJson(template));
            move.moveName = "Rage_Ultimate";
            move.requiresExplicitSelection = true;
            var attacks = UnityEngine.Object.Instantiate(template.sourcePair.attacks);
            attacks.steps = attacks.steps.Take(3).ToArray();
            var reactions = UnityEngine.Object.Instantiate(template.sourcePair.reactions);
            reactions.segments = reactions.segments.Take(3).ToArray();
            if (attacks.steps.Length != 3 || reactions.segments.Length != 3)
                throw new InvalidOperationException("Ultimate requires three authored attack/reaction cycles.");
            foreach (var step in attacks.steps)
                step.stepId = step.stepId.Replace("Heavy_Eragon_Standing", "Rage_Ultimate");
            foreach (var segment in reactions.segments)
                segment.strikeId = segment.strikeId.Replace("Heavy_Eragon_Standing", "Rage_Ultimate");
            reactions.segments[2].terminal = true;
            if (!attacks.TryValidate(out string a) || !reactions.TryValidate(out a))
                throw new InvalidOperationException(a);
            move.sourcePair.attacks = SaveAsset("Rage_Ultimate_Attacks", attacks);
            move.sourcePair.reactions = SaveAsset("Rage_Ultimate_Reactions", reactions);
            var definition = UnityEngine.Object.Instantiate(template.actionDefinition);
            definition.actionId = "Rage_Ultimate";
            definition.displayName = "Rage Ultimate";
            definition.contacts = definition.contacts.Take(3).ToArray();
            foreach (var contact in definition.contacts)
            {
                contact.strikeId = contact.strikeId.Replace("Heavy_Eragon_Standing", "Rage_Ultimate");
                contact.continuation = "Continue three authored cycles; server owns all damage and turn timing.";
            }
            definition.presentationProfile.label = "Rage_Ultimate";
            float lastContact = definition.contacts.Last().seconds;
            definition.presentationProfile.cues = definition.presentationProfile.cues
                .Where(c => c.seconds <= lastContact + .01f).ToArray();
            definition.gameplayTrigger = "RAGE ACTION_STARTED kind=ULTIMATE, slot:null, three hits.";
            definition.recovery = "finalOfTurn:false holds the terminal source pose until the next server action.";
            definition.presentation = "Three existing authored cycles; unchanged native animation and audio.";
            move.actionDefinition = SaveDefinition("Rage_Ultimate_" + fighter.name, definition);
            return move;
        }
    }
}
