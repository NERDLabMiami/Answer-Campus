using UnityEngine;
using System.Collections;

namespace VNEngine
{
 
    public class EnterMultipleActorNode : Node
    {

        public string[] actor_name;
        public Dialogue_Source actor_name_from = Dialogue_Source.Text_From_Editor;    // Does our speakers name come from the editor, or a CSV?
        private string[] actual_actor_name;   // Value actually used within script. It's value depends on what actor_name_from is set to
        public Entrance_Type entrance_type;
        public float fade_in_time = 1.0f;   // How long it takes to fade in, if the fade_in bool is true
        public Actor_Positions[] destination; // Which space the will occupy
        public Transform[] custom_position;




        public override void Run_Node()
        {
            actual_actor_name = new string[actor_name.Length];
            bool any_fading = false;

            for (int i = 0; i < actor_name.Length; i++)
            {
                actual_actor_name[i] = VNSceneManager.GetStringFromSource(actor_name[i], actor_name_from);

                // Already on the scene: leave it alone and keep entering the others
                if (ActorManager.Is_Actor_On_Scene(actual_actor_name[i]))
                {
                    Debug.Log("Actor " + actual_actor_name[i] + " already on scene");
                    continue;
                }

                if (VNSceneManager.verbose_debug_logs)
                    Debug.Log("Creating new actor " + actual_actor_name[i]);

                Actor actor_script;
                if (destination[i] == Actor_Positions.CUSTOM && custom_position != null && i < custom_position.Length && custom_position[i] != null)
                    actor_script = ActorManager.Instantiate_Actor(actual_actor_name[i], destination[i], custom_position[i]);
                else
                    actor_script = ActorManager.Instantiate_Actor(actual_actor_name[i], destination[i]);

                SaveManager.SetSaveFeature(this, actor_script.gameObject);

                switch (entrance_type)
                {
                    case Entrance_Type.Slide_In:
                        actor_script.Slide_In(destination[i], 2.0f);
                        break;
                    case Entrance_Type.Fade_In:
                        actor_script.Place_At_Position(destination[i]);
                        actor_script.Fade_In(fade_in_time);
                        any_fading = true;
                        break;
                    case Entrance_Type.None:
                        break;
                }
            }

            // Finish exactly once (finishing once per actor would skip the following nodes).
            // Slide_In never waited in the single-actor node either, so only a fade waits.
            if (any_fading)
                StartCoroutine(Wait(fade_in_time + 0.2f));
            else
                Finish_Node();
        }

        IEnumerator Wait(float how_long)
        {
            yield return new WaitForSeconds(how_long);
            Finish_Node();
        }

        public override void Button_Pressed()
        {
            //Finish_Node();
        }


        public override void Finish_Node()
        {
            //StopAllCoroutines();

            base.Finish_Node();
        }
    }
}