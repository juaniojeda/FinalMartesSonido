using UnityEngine;
namespace GuardianesDelUmbral
{
    /// <summary>One guardian's non-platform trial; the encounter owns its lifecycle.</summary>
    public abstract class GuardianTrial : MonoBehaviour
    {
        public GuardianLevel level;
        public GuardianEncounter encounter;
        [Range(1,2)] public int stage=1;
        public abstract bool IsActive { get; }
        public abstract bool IsComplete { get; }
        public abstract string Objective { get; }
        public abstract string ProgressLabel { get; }
        public virtual Transform GuideTarget => null;
        public abstract void BeginTrial();
        public abstract void ResetTrial();
        public abstract bool TryInteract(GuardianInteractable item);
        public abstract string Prompt(GuardianInteractable item);
        public virtual bool ShowsInteractionKey(GuardianInteractable item) => true;
        public virtual void RetireTrial() { }
    }
}
