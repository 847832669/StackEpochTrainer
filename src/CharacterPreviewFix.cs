using System;
using CryingSnow.StackCraft;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace StackEpochTrainer
{
    internal sealed class CharacterPreviewFix : MonoBehaviour
    {
        // The character editor and the native encyclopedia put their preview cards at
        // the same world position, and both cameras see every layer. Move just the
        // editor's rig (including its camera) beyond the other camera's 5.28-unit range.
        private const float PreviewSeparation = 32f;
        private static Action<CharacterEditorPreviewRenderer> setupPreview;
        private CharacterEditorPreviewRenderer renderer;
        private Camera previewCamera;
        private RawImage previewImage;
        private float retryAfter;

        internal static void Install(Harmony harmony)
        {
            var type = typeof(CharacterEditorPreviewRenderer);
            setupPreview = (Action<CharacterEditorPreviewRenderer>)Delegate.CreateDelegate(
                typeof(Action<CharacterEditorPreviewRenderer>), AccessTools.DeclaredMethod(type, "SetupPreview", Type.EmptyTypes));
            harmony.Patch(AccessTools.DeclaredMethod(type, "OnEnable", Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(CharacterPreviewFix), "Attach"));
        }

        private static void Attach(CharacterEditorPreviewRenderer __instance,
            Transform ___previewRoot, Camera ___previewCamera, RawImage ___previewImage)
        {
            if (___previewRoot == null || ___previewCamera == null || ___previewImage == null ||
                __instance.GetComponent<CharacterPreviewFix>() != null) return;

            var fix = __instance.gameObject.AddComponent<CharacterPreviewFix>();
            fix.renderer = __instance;
            fix.previewCamera = ___previewCamera;
            fix.previewImage = ___previewImage;
            if (___previewCamera.transform.IsChildOf(___previewRoot))
                ___previewRoot.position += Vector3.up * PreviewSeparation;
        }

        private void LateUpdate()
        {
            if (renderer == null || !renderer.isActiveAndEnabled || previewCamera == null || previewImage == null)
                return;

            var target = previewCamera.targetTexture;
            if (target != null && target.IsCreated() && previewImage.texture == target && previewCamera.enabled)
                return;

            // A display/render-target reset can leave the open editor showing an empty
            // RawImage until the next edit. Repair it even while the life tree pauses time.
            float now = Time.realtimeSinceStartup;
            if (now < retryAfter) return;
            retryAfter = now + 0.25f;
            if (target == null || previewImage.texture != target)
            {
                setupPreview(renderer);
                target = previewCamera.targetTexture;
            }
            if (target != null && (target.IsCreated() || target.Create())) previewCamera.enabled = true;
        }
    }
}
