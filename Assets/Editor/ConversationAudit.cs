// ConversationAudit.cs
// Editor tool: walks every conversation in a scene the way the game does and flags
// node-structure problems that cause visual blips (pop-in entrances, exits that don't
// fade, redundant fades, double entrances, actors that aren't on stage, black screens).
//
// The house rules it checks:
//   * A conversation opens with its actors entered while the screen is still black,
//     then "Fade in from Black" + DisableForeground, so actors appear with the background.
//   * Actors who join after the conversation has started enter with Fade_In.
//   * Actors who leave fade out (ExitActor / ExitAllActors with fade_out).
//
// Menu: VN Engine > Audit Conversations > Open Scenes / All Location Scenes.
// Results go to the Console; click an entry to select the offending node.

#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VNEngine.EditorTools
{
    public static class ConversationAudit
    {
        const string LocationScenesFolder = "Assets/Scenes/Locations";

        [MenuItem("VN Engine/Audit Conversations/Open Scenes")]
        public static void AuditOpenScenes()
        {
            int total = 0;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (s.isLoaded) total += AuditScene(s);
            }
            Debug.Log($"[ConversationAudit] Done. {total} issue(s) in open scenes.");
        }

        [MenuItem("VN Engine/Audit Conversations/All Location Scenes")]
        public static void AuditAllLocationScenes()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            SceneSetup[] setup = EditorSceneManager.GetSceneManagerSetup();
            string[] paths = AssetDatabase.FindAssets("t:Scene", new[] { LocationScenesFolder })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p).ToArray();

            int total = 0;
            try
            {
                for (int i = 0; i < paths.Length; i++)
                {
                    EditorUtility.DisplayProgressBar("Auditing conversations", paths[i], (float)i / paths.Length);
                    Scene s = EditorSceneManager.OpenScene(paths[i], OpenSceneMode.Single);
                    total += AuditScene(s);
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                if (setup != null && setup.Length > 0)
                    EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
            Debug.Log($"[ConversationAudit] Done. {total} issue(s) across {paths.Length} location scene(s).");
        }

        // ------------------------------------------------------------------ model

        enum Severity { Error, Warning, Info }

        class Issue
        {
            public Severity severity;
            public string rule, detail, conversation;
            public int index;
            public Node node;
            public bool orphan;
        }

        struct State
        {
            public bool? black;          // null = unknown (scene start)
            public HashSet<string> actors;
            public bool spoke;           // a line has been shown since the last reveal

            public State Copy() => new State { black = black, actors = new HashSet<string>(actors), spoke = spoke };
            public string Key() => $"{black}|{spoke}|{string.Join(",", actors.OrderBy(a => a))}";
        }

        class Conv
        {
            public ConversationManager cm;
            public string path;
            public List<Node> nodes;
        }

        // ------------------------------------------------------------------ scene walk

        static int AuditScene(Scene scene)
        {
            var cms = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<ConversationManager>(true))
                .ToList();
            if (cms.Count == 0) return 0;

            var convs = cms.ToDictionary(cm => cm, cm => new Conv
            {
                cm = cm,
                path = PathOf(cm.transform),
                nodes = NodesOf(cm.transform)
            });

            ConversationManager start = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<VNSceneManager>(true))
                .Select(m => m.starting_conversation).FirstOrDefault(c => c != null);

            var issues = new Dictionary<(Node, string), Issue>();
            var reached = new HashSet<ConversationManager>();

            if (start != null)
                Simulate(convs, start, new State { black = null, actors = new HashSet<string>() }, issues, reached, false);

            // Conversations nothing in the scene can reach: audit them as if entered from black.
            var unreached = convs.Keys.Where(c => !reached.Contains(c) && convs[c].nodes.Count > 0).ToList();
            var referencedByUnreached = new HashSet<ConversationManager>(
                unreached.SelectMany(c => convs[c].nodes.SelectMany(RefsOf))
                         .Concat(unreached.Select(c => c.start_conversation_when_done))
                         .Where(c => c != null));
            var orphanRoots = unreached.Where(c => !referencedByUnreached.Contains(c)).ToList();
            foreach (var root in orphanRoots)
                Simulate(convs, root, new State { black = true, actors = new HashSet<string>() }, issues, reached, true);

            Report(scene, issues.Values.ToList(), orphanRoots.Select(c => convs[c].path).ToList());
            return issues.Count;
        }

        static void Simulate(Dictionary<ConversationManager, Conv> convs, ConversationManager entry, State entryState,
                             Dictionary<(Node, string), Issue> issues, HashSet<ConversationManager> reached, bool orphan)
        {
            var seen = new HashSet<(ConversationManager, int, string)>();
            var stack = new Stack<(ConversationManager cm, int i, State st)>();
            stack.Push((entry, 0, entryState));

            while (stack.Count > 0)
            {
                var (cm, startIdx, st) = stack.Pop();
                if (cm == null || !convs.TryGetValue(cm, out Conv conv)) continue;
                if (!seen.Add((cm, startIdx, st.Key()))) continue;
                reached.Add(cm);

                bool stopped = false;
                for (int i = startIdx; i < conv.nodes.Count; i++)
                {
                    Node n = conv.nodes[i];
                    void Flag(Severity sev, string rule, string detail)
                    {
                        if (orphan && (rule == "SPEAKER_NOT_ON_STAGE" || rule == "IMAGE_CHANGE_OFFSTAGE" || rule == "EXIT_NOT_ON_STAGE"))
                            return; // stage contents unknown for orphans
                        var k = (n, rule);
                        if (!issues.ContainsKey(k))
                            issues[k] = new Issue { severity = sev, rule = rule, detail = detail, conversation = conv.path, index = i, node = n, orphan = orphan };
                    }

                    Step(n, ref st, Flag);

                    // Branching
                    var refs = RefsOf(n).ToList();
                    if (refs.Count > 0)
                    {
                        foreach (var r in refs) stack.Push((r, 0, st.Copy()));
                        if (IsBranchOnly(n)) { stopped = true; break; }
                        if (n is ShowChoiceNode sc && sc.choices != null && sc.choices.Count > 0 &&
                            sc.choices.All(c => c.nextConversation != null)) { stopped = true; break; }
                    }
                    if (IsTerminal(n) || (IsBranchOnly(n) && refs.Count == 0)) { stopped = true; break; }
                }

                if (!stopped && cm.start_conversation_when_done != null)
                    stack.Push((cm.start_conversation_when_done, 0, st.Copy()));
            }
        }

        delegate void FlagFn(Severity sev, string rule, string detail);

        static void Step(Node n, ref State st, FlagFn flag)
        {
            switch (n)
            {
                case EnterActorNode e:
                    Enter(new[] { e.actor_name }, e.entrance_type, ref st, flag);
                    break;

                case EnterMultipleActorNode em:
                    Enter(em.actor_name ?? new string[0], em.entrance_type, ref st, flag);
                    break;

                case ExitActorNode x:
                    if (st.black != null && !st.actors.Contains(x.actor_name))
                        flag(Severity.Warning, "EXIT_NOT_ON_STAGE", $"'{x.actor_name}' is not on stage on this path");
                    else if (st.black == false && !x.fade_out)
                        flag(Severity.Warning, "EXIT_NOT_FADE", $"'{x.actor_name}' {(x.slide_out ? "slides" : "pops")} out; set fade_out");
                    st.actors.Remove(x.actor_name);
                    break;

                case ExitAllActorsNode xa:
                    if (st.black == false && st.actors.Count > 0 && !xa.fade_out)
                        flag(Severity.Warning, "EXITALL_NOT_FADE", $"{string.Join(", ", st.actors)} {(xa.slide_out ? "slide" : "pop")} out; set fade_out");
                    if (st.black == true && st.actors.Count > 0 && xa.fade_out)
                        flag(Severity.Info, "EXITALL_FADE_WHILE_BLACK", "fade happens behind black (1s dead time); move above the fade to black");
                    st.actors.Clear();
                    break;

                case SetBackgroundTransparent sb when sb.set_foreground:
                    if (sb.fade_in && !sb.fade_out)
                    {
                        if (st.black == true)
                            flag(Severity.Info, "REDUNDANT_FADE_TO_BLACK", "already black (no-op)");
                        else if (st.black == false && st.actors.Count > 0)
                            flag(Severity.Info, "FADE_TO_BLACK_ACTORS_ON", $"{string.Join(", ", st.actors)} still on stage; exit them (fade) before the fade to black");
                        st.black = true;
                    }
                    else if (sb.fade_out && !sb.fade_in)
                    {
                        if (st.black == false)
                            flag(Severity.Info, "REDUNDANT_FADE_IN", "screen already visible (no-op)");
                        st.black = false;
                        st.spoke = false;
                    }
                    if ((sb.fade_in || sb.fade_out) && !sb.wait_for_all_fading)
                        flag(Severity.Info, "FADE_NO_WAIT", "next node runs during the fade");
                    break;

                case SetBackground bg:
                    if (st.black == false && (bg.fade_in || bg.fade_out))
                        flag(Severity.Warning, "BG_FADE_WHILE_VISIBLE", "background dips to black behind visible actors");
                    break;

                case DisableForegroundNode _:
                    if (st.black == true)
                        flag(Severity.Warning, "SNAP_REVEAL", "foreground disabled while black: hard cut instead of a fade");
                    if (st.black != null) st.black = false;
                    break;

                case DialogueNode d:
                    if (st.black == true)
                        flag(Severity.Error, "DIALOGUE_WHILE_BLACK", $"{d.actor}: \"{Trim(d.text)}\" plays on a black screen");
                    else if (st.black == false && !string.IsNullOrEmpty(d.actor) && d.actor != "?" && !st.actors.Contains(d.actor))
                        flag(Severity.Warning, "SPEAKER_NOT_ON_STAGE", $"speaker '{d.actor}' is not on stage (on stage: {string.Join(", ", st.actors)})");
                    st.spoke = true;
                    break;

                case ChangeActorImageNode ci:
                    if (st.black != null && !string.IsNullOrEmpty(ci.actor_name) && !st.actors.Contains(ci.actor_name))
                        flag(Severity.Warning, "IMAGE_CHANGE_OFFSTAGE", $"'{ci.actor_name}' is not on stage");
                    break;

                case ShowChoiceNode _:
                case ChoiceNode _:
                    st.spoke = true;
                    break;
            }
        }

        static void Enter(string[] names, Entrance_Type type, ref State st, FlagFn flag)
        {
            foreach (string a in names)
            {
                if (string.IsNullOrEmpty(a)) continue;
                if (st.actors.Contains(a))
                    flag(Severity.Warning, "DOUBLE_ENTRANCE", $"'{a}' is already on stage");
                else if (st.black == false && !st.spoke)
                    flag(Severity.Warning, "ENTER_AFTER_REVEAL", $"'{a}' enters after the fade-in; move this node above 'Fade in from Black'");
                else if (st.black == false && type != Entrance_Type.Fade_In)
                    flag(Severity.Warning, "MIDCONV_ENTER_NOT_FADE", $"'{a}' enters with {type}; mid-conversation entrances should use Fade_In");
                st.actors.Add(a);
            }
        }

        // ------------------------------------------------------------------ helpers

        static bool IsBranchOnly(Node n) =>
            n is ChoiceNode || n is ChangeConversationNode || n is CharacterStageRouterNode || n is CharacterFootballRouterNode;

        static bool IsTerminal(Node n) =>
            n is LoadSceneNode || (n is NodeCutscene c && !string.IsNullOrEmpty(c.targetScene));

        // Every ConversationManager a node points at (fields, lists, UnityEvent targets).
        static IEnumerable<ConversationManager> RefsOf(Node n)
        {
            var so = new SerializedObject(n);
            var it = so.GetIterator();
            var found = new List<ConversationManager>();
            while (it.Next(true))
            {
                if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                Object o = it.objectReferenceValue;
                ConversationManager cm = o as ConversationManager;
                if (cm == null && o is GameObject go) cm = go.GetComponent<ConversationManager>();
                if (cm != null && !found.Contains(cm)) found.Add(cm);
            }
            return found;
        }

        // Mirrors ConversationManager.Start(): GetComponentsInChildren<Node>() in hierarchy order,
        // skipping inactive children (the conversation root itself is included regardless).
        static List<Node> NodesOf(Transform root)
        {
            var list = new List<Node>();
            void Walk(Transform t, bool isRoot)
            {
                if (!isRoot && !t.gameObject.activeSelf) return;
                list.AddRange(t.GetComponents<Node>());
                foreach (Transform c in t) Walk(c, false);
            }
            Walk(root, true);
            return list;
        }

        static string PathOf(Transform t)
        {
            var parts = new List<string>();
            for (; t != null; t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        static string Trim(string s) => string.IsNullOrEmpty(s) ? "" : (s.Length > 40 ? s.Substring(0, 40) + "…" : s);

        static void Report(Scene scene, List<Issue> issues, List<string> orphanRoots)
        {
            if (orphanRoots.Count > 0)
                Debug.Log($"[ConversationAudit] {scene.name}: {orphanRoots.Count} conversation(s) unreachable from the scene's start " +
                          $"(audited as if entered from black):\n  " + string.Join("\n  ", orphanRoots));

            foreach (var group in issues.OrderBy(x => x.conversation).ThenBy(x => x.index).GroupBy(x => x.conversation))
            {
                foreach (var x in group)
                {
                    string msg = $"[ConversationAudit] {scene.name} › {x.conversation}{(x.orphan ? " (unreachable)" : "")}\n" +
                                 $"  #{x.index} '{x.node.name}' <{x.node.GetType().Name}> {x.rule}: {x.detail}";
                    switch (x.severity)
                    {
                        case Severity.Error: Debug.LogError(msg, x.node); break;
                        case Severity.Warning: Debug.LogWarning(msg, x.node); break;
                        default: Debug.Log(msg, x.node); break;
                    }
                }
            }

            var sb = new StringBuilder($"[ConversationAudit] {scene.name}: {issues.Count} issue(s)");
            foreach (var g in issues.GroupBy(x => x.rule).OrderByDescending(g => g.Count()))
                sb.Append($"\n  {g.Key}: {g.Count()}");
            Debug.Log(sb.ToString());
        }
    }
}
#endif
