using System.Collections;
using UnityEngine;
using VNEngine;

// Triggers navigation to a new scene, optionally saving first.
// All overlay / transition visuals are owned by HomeCutsceneController in Home.unity.
public class NodeCutscene : Node
{
    [Header("Navigation")]
    [Tooltip("Scene to load. Leave empty to just save and advance the conversation.")]
    public string targetScene;

    [Header("Save")]
    [Tooltip("Call SaveManager.Save() before navigating.")]
    public bool triggerSave = false;

    [Header("Transition")]
    [Tooltip("Before navigating, hide the UI, fade out all actors and fade to black " +
             "(steps already done are skipped). Keeps every scene exit uniform.")]
    public bool standardExit = true;

    public override void Run_Node()
    {
        StartCoroutine(PlayCutscene());
    }

    private IEnumerator PlayCutscene()
    {
        if (triggerSave)
        {
            try
            {
                SaveFile saveFile = new SaveFile();
                saveFile.Save();
                // Record the destination as the saved scene so loading always
                // restores the player at the target, not the source scene.
                if (!string.IsNullOrEmpty(targetScene))
                {
                    saveFile.current_scene = targetScene;
                    saveFile.current_conv  = "";
                    SaveManager.AddNewSave(saveFile);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError("Save failed: " + e);
            }
            yield return new WaitForSeconds(0.6f);
        }

        if (!string.IsNullOrEmpty(targetScene))
        {
            if (standardExit)
                yield return SceneExitTransition.StandardExit();
            LocationRouter.Go(targetScene);
        }
        else
        {
            Finish_Node();
        }
    }

    public override void Finish_Node()
    {
        StopAllCoroutines();
        base.Finish_Node();
    }
}
