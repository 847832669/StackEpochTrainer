using UnityEngine;

namespace StackEpochTrainer
{
    [DefaultExecutionOrder(-9999)]
    public sealed class TrainerRuntime : MonoBehaviour
    {
        internal Trainer Owner { get; set; }

        private void Update() { if (!ReferenceEquals(Owner, null)) Owner.Tick(); }
        private void LateUpdate() { if (!ReferenceEquals(Owner, null)) Owner.RefreshCards(); }
        private void OnGUI() { if (!ReferenceEquals(Owner, null)) Owner.DrawRuntimeUI(); }
        private void OnDisable() { if (!ReferenceEquals(Owner, null)) Owner.SuspendRuntime(); }
        private void OnDestroy() { if (!ReferenceEquals(Owner, null)) Owner.DetachRuntime(); }
    }
}
