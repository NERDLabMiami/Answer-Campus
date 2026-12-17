using UnityEngine;
using System.Collections;

namespace VNEngine
{
    public class Quit : MonoBehaviour
    {
        public void Quit_Application()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false; // Application.Quit does nothing in the editor
#else
            Application.Quit();
#endif
        }
    }
}