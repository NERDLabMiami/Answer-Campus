using UnityEngine;
using FMODUnity;

namespace VNEngine
{
    // Plays special music for a conversation in place of the location's soundtrack and drums.
    // Use one node to start a theme, more nodes with the same theme to move it to another phase, and
    // one set to Return To Location Music if the location's music should come back afterwards.
    // Leaving the scene ends the theme by itself.
    public class SetMusicNode : Node
    {
        public enum MusicAction { PlayTheme, ReturnToLocationMusic }

        public MusicAction action = MusicAction.PlayTheme;

        [Tooltip("An FMOD event under Conversation/. Only used by Play Theme.")]
        public EventReference theme;
        [Tooltip("Which loop of the theme to play. Only used by Play Theme.")]
        public FMODAudioManager.MusicPhase phase = FMODAudioManager.MusicPhase.Opening;

        [Tooltip("Seconds the previous music takes to fade out. Changing phase within a theme uses the fades set up in FMOD.")]
        public float fadeOutTime = 1.0f;

        public override void Run_Node()
        {
            if (FMODAudioManager.Instance != null)
            {
                if (action == MusicAction.ReturnToLocationMusic)
                    FMODAudioManager.Instance.StopConversationMusic(fadeOutTime);
                else if (theme.IsNull)
                    Debug.LogWarning("Set Music node has no theme", gameObject);
                else
                    FMODAudioManager.Instance.PlayConversationMusic(theme, phase, fadeOutTime);
            }

            Finish_Node();
        }
    }
}
