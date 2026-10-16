using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Ferry.EditorTools
{
    /// <summary>Настройка импорта персонажей и создание Animator-контроллеров гребца и пассажира.</summary>
    public static class FerryAnimationSetup
    {
        private const string FerrymanPath = "Assets/Models/Characters/Ferryman.fbx";
        private const string PassengerPath = "Assets/Models/Characters/Passenger.fbx";
        private const string AnimDir = "Assets/Animation";

        [MenuItem("Ferry/Setup Animations")]
        public static void Setup()
        {
            ConfigureImport(FerrymanPath);
            ConfigureImport(PassengerPath);

            Directory.CreateDirectory(AnimDir);
            BuildFerrymanController();
            BuildPassengerController();
            AssetDatabase.SaveAssets();
            Debug.Log("Ferry: анимации настроены");
        }

        private static void ConfigureImport(string path)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importAnimation = true;
            importer.importBlendShapes = false;
            importer.globalScale = 1f;

            var clips = importer.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.loopTime = true;
                c.loopPose = true;
                c.name = c.name.Contains("|") ? c.name.Substring(c.name.LastIndexOf('|') + 1) : c.name;
            }

            importer.clipAnimations = clips;
            importer.SaveAndReimport();
            var names = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).Select(c => $"{c.name} ({c.length:0.00}s)");
            Debug.Log($"Ferry: {path} клипы: {string.Join(", ", names)}");
        }

        private static AnimationClip Clip(string path, string name)
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .FirstOrDefault(c => c.name == name || c.name.EndsWith("|" + name));
            if (clip == null)
            {
                Debug.LogError($"Нет клипа {name} в {path}");
            }

            return clip;
        }

        private static AnimatorState AddState(AnimatorStateMachine sm, string name, Motion motion, Vector3 position)
        {
            AnimatorState state = sm.AddState(name, position);
            state.motion = motion;
            return state;
        }

        private static AnimatorStateTransition Link(AnimatorState from, AnimatorState to, float duration)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = duration;
            return t;
        }

        private static void BuildFerrymanController()
        {
            const string path = AnimDir + "/Ferryman.controller";
            AssetDatabase.DeleteAsset(path);
            AnimatorController c = AnimatorController.CreateAnimatorControllerAtPath(path);
            c.AddParameter("Rowing", AnimatorControllerParameterType.Bool);
            c.AddParameter("RowSpeed", AnimatorControllerParameterType.Float);
            c.parameters.First(p => p.name == "RowSpeed").defaultFloat = 1f;
            var ps = c.parameters;
            ps[ps.ToList().FindIndex(p => p.name == "RowSpeed")].defaultFloat = 1f;
            c.parameters = ps;

            AnimatorStateMachine sm = c.layers[0].stateMachine;
            AnimatorState idle = AddState(sm, "Idle", Clip(FerrymanPath, "Idle"), new Vector3(250, 40));
            AnimatorState row = AddState(sm, "Row", Clip(FerrymanPath, "Row"), new Vector3(250, 160));
            row.speedParameterActive = true;
            row.speedParameter = "RowSpeed";
            sm.defaultState = idle;

            AnimatorStateTransition toRow = Link(idle, row, 0.35f);
            toRow.AddCondition(AnimatorConditionMode.If, 0f, "Rowing");
            AnimatorStateTransition toIdle = Link(row, idle, 0.45f);
            toIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "Rowing");
        }

        private static void BuildPassengerController()
        {
            const string path = AnimDir + "/Passenger.controller";
            AssetDatabase.DeleteAsset(path);
            AnimatorController c = AnimatorController.CreateAnimatorControllerAtPath(path);
            c.AddParameter("Walking", AnimatorControllerParameterType.Bool);
            c.AddParameter("Seated", AnimatorControllerParameterType.Bool);

            AnimatorStateMachine sm = c.layers[0].stateMachine;
            AnimatorState idle = AddState(sm, "Idle", Clip(PassengerPath, "Idle"), new Vector3(250, 40));
            AnimatorState walk = AddState(sm, "Walk", Clip(PassengerPath, "Walk"), new Vector3(250, 160));
            AnimatorState sit = AddState(sm, "Sit", Clip(PassengerPath, "Sit"), new Vector3(250, 280));
            sm.defaultState = idle;

            Link(idle, walk, 0.2f).AddCondition(AnimatorConditionMode.If, 0f, "Walking");
            Link(walk, idle, 0.2f).AddCondition(AnimatorConditionMode.IfNot, 0f, "Walking");

            AnimatorStateTransition idleToSit = Link(idle, sit, 0.3f);
            idleToSit.AddCondition(AnimatorConditionMode.If, 0f, "Seated");
            AnimatorStateTransition walkToSit = Link(walk, sit, 0.3f);
            walkToSit.AddCondition(AnimatorConditionMode.If, 0f, "Seated");

            AnimatorStateTransition sitToWalk = Link(sit, walk, 0.3f);
            sitToWalk.AddCondition(AnimatorConditionMode.IfNot, 0f, "Seated");
            sitToWalk.AddCondition(AnimatorConditionMode.If, 0f, "Walking");
            AnimatorStateTransition sitToIdle = Link(sit, idle, 0.3f);
            sitToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "Seated");
            sitToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "Walking");
        }
    }
}
