using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace VNEngine
{
    // Shared screen-transition helpers so every conversation fades the same way.
    //
    // Fades always start from the image's CURRENT alpha (a disabled image counts as fully
    // transparent), so a redundant fade is a no-op instead of a flash: fading to black while
    // already black does nothing, and fading in while already visible does nothing.
    public static class SceneExitTransition
    {
        public const float DefaultFadeTime = 1f;

        // True when the foreground is covering the screen.
        public static bool IsBlack()
        {
            if (UIManager.ui_manager == null || UIManager.ui_manager.foreground == null) return false;
            Image fg = UIManager.ui_manager.foreground;
            return fg.gameObject.activeInHierarchy && fg.color.a >= 0.99f;
        }

        // Fades an image's alpha from where it is now to `target_alpha`.
        // A disabled image is treated as transparent and is enabled first.
        public static IEnumerator FadeImageTo(Image img, float target_alpha, float over_time)
        {
            if (img == null) yield break;

            Color c = img.color;
            if (!img.gameObject.activeSelf)
            {
                c.a = 0f;
                img.color = c;
                img.gameObject.SetActive(true);
            }

            float start = Mathf.Clamp01(c.a);
            if (Mathf.Approximately(start, target_alpha) || over_time <= 0f)
            {
                c.a = target_alpha;
                img.color = c;
                yield break;
            }

            // Scale duration by remaining distance so a half-faded image doesn't take a full fade.
            float duration = over_time * Mathf.Abs(target_alpha - start);
            float t = 0f;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                c.a = Mathf.Lerp(start, target_alpha, t / duration);
                img.color = c;
                yield return null;
            }
            c.a = target_alpha;
            img.color = c;
        }

        // Fades the foreground to opaque black (no-op if already black).
        public static IEnumerator FadeToBlack(float over_time = DefaultFadeTime)
        {
            if (UIManager.ui_manager == null || UIManager.ui_manager.foreground == null) yield break;
            if (IsBlack()) yield break;
            yield return FadeImageTo(UIManager.ui_manager.foreground, 1f, over_time);
        }

        // Standard ending used before leaving a scene:
        // hide the dialogue UI, fade every actor out, then fade to black.
        // Steps that are already done (no actors, already black) are skipped.
        public static IEnumerator StandardExit(float over_time = DefaultFadeTime)
        {
            if (VNSceneManager.scene_manager != null)
                VNSceneManager.scene_manager.Show_UI(false);

            bool black = IsBlack();

            if (ActorManager.actors_on_scene.Count > 0)
            {
                for (int x = ActorManager.actors_on_scene.Count - 1; x >= 0; x--)
                {
                    Actor actor = ActorManager.actors_on_scene[x];
                    if (actor == null) continue;
                    if (black) ActorManager.Remove_Actor(actor);   // invisible anyway, don't wait
                    else actor.Fade_Out(over_time);
                }

                float timeout = over_time + 1f;
                while (ActorManager.actors_on_scene.Count > 0 && timeout > 0f)
                {
                    timeout -= Time.unscaledDeltaTime;
                    yield return null;
                }
            }

            yield return FadeToBlack(over_time);
        }
    }
}
