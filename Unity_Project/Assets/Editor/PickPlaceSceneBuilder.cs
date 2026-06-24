using System.Collections.Generic;
using System.IO;
using RLPickPlace;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.Robotics.UrdfImporter;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RLPickPlace.Editor
{
    /// <summary>Creates the complete reproducible training scene from source assets.</summary>
    public static class PickPlaceSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/PandaPickPlace.unity";
        private const string UrdfPath = "Assets/Robots/FrankaPanda/panda.urdf";

        [MenuItem("RL Pick Place/Build Training Scene")]
        public static void BuildTrainingScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject environment = new("PandaPickPlaceEnvironment");

            CreateLighting();
            CreateCamera(environment.transform);
            CreateTable(environment.transform);
            Rigidbody taskObject = CreateTaskObject(environment.transform);
            Transform target = CreateTarget(environment.transform);

            GameObject robot = ImportPanda(environment.transform);
            if (robot == null)
                throw new FileNotFoundException("Panda URDF import failed", UrdfPath);

            ArticulationBody[] armJoints = FindBodies(robot.transform,
                "panda_link1", "panda_link2", "panda_link3", "panda_link4",
                "panda_link5", "panda_link6", "panda_link7");
            ArticulationBody[] fingerJoints = FindBodies(robot.transform,
                "panda_leftfinger", "panda_rightfinger");
            Transform hand = FindDeep(robot.transform, "panda_hand");
            Transform endEffector = FindDeep(robot.transform, "panda_grasptarget") ?? hand;
            Transform baseLink = FindDeep(robot.transform, "panda_link0");
            if (hand == null || baseLink == null)
                throw new MissingReferenceException("Imported Panda hierarchy is missing required hand/base links.");

            baseLink.GetComponent<ArticulationBody>().immovable = true;
            robot.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            robot.transform.localRotation = Quaternion.identity;

            // PyBullet OBJ visual origins do not match this importer's coordinate convention.
            // Keep all URDF physics components, hide only the offset renderers, and overlay a
            // deterministic connected visualization driven by the articulation link transforms.
            foreach (Renderer renderer in robot.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = false;
            Transform[] visualAnchors =
            {
                baseLink.transform,
                armJoints[0].transform, armJoints[1].transform, armJoints[2].transform,
                armJoints[3].transform, armJoints[4].transform, armJoints[5].transform,
                armJoints[6].transform, hand
            };
            RobotVisualRig visualRig = robot.AddComponent<RobotVisualRig>();
            visualRig.Configure(visualAnchors,
                CreateMaterial("RobotLinkMaterial", new Color(0.92f, 0.94f, 0.96f), 0.15f, 0.72f),
                CreateMaterial("RobotJointMaterial", new Color(0.055f, 0.075f, 0.095f), 0.25f, 0.58f));

            RobotArmController arm = robot.AddComponent<RobotArmController>();
            arm.Configure(armJoints, fingerJoints);

            FingerContactSensor left = fingerJoints[0].gameObject.AddComponent<FingerContactSensor>();
            FingerContactSensor right = fingerJoints[1].gameObject.AddComponent<FingerContactSensor>();
            GraspController grasp = hand.gameObject.AddComponent<GraspController>();
            grasp.Configure(left, right, arm, taskObject, endEffector);

            EpisodeMetricsRecorder metrics = environment.AddComponent<EpisodeMetricsRecorder>();
            PickPlaceAgent agent = robot.AddComponent<PickPlaceAgent>();
            agent.MaxStep = 2000;
            agent.Configure(arm, grasp, environment.transform, endEffector, taskObject, target, metrics);

            foreach (DecisionRequester existingRequester in robot.GetComponents<DecisionRequester>())
                Object.DestroyImmediate(existingRequester);

            BehaviorParameters[] existingBehaviors = robot.GetComponents<BehaviorParameters>();
            if (existingBehaviors.Length == 0)
                existingBehaviors = new[] { robot.AddComponent<BehaviorParameters>() };
            foreach (BehaviorParameters behavior in existingBehaviors)
                ConfigureBehavior(behavior);

            DecisionRequester requester = robot.AddComponent<DecisionRequester>();
            requester.DecisionPeriod = 5;
            requester.TakeActionsBetweenDecisions = true;

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"Created training scene: {ScenePath}");
        }

        [MenuItem("RL Pick Place/Build Windows Training Environment")]
        public static void BuildWindowsTrainingEnvironment()
        {
            if (!File.Exists(Path.GetFullPath(Path.Combine(Application.dataPath, "../", ScenePath))))
                BuildTrainingScene();

            string outputDirectory = Path.GetFullPath(
                Path.Combine(Application.dataPath, "../..", "Builds", "PandaPickPlace"));
            Directory.CreateDirectory(outputDirectory);
            string executablePath = Path.Combine(outputDirectory, "PandaPickPlace.exe");
            BuildPlayerOptions options = new()
            {
                scenes = new[] { ScenePath },
                locationPathName = executablePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            };
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new System.InvalidOperationException($"Training build failed: {report.summary.result}");
            Debug.Log($"Created Windows training environment: {executablePath}");
        }

        private static void ConfigureBehavior(BehaviorParameters behavior)
        {
            behavior.BehaviorName = "PandaPickPlace";
            behavior.BrainParameters.VectorObservationSize = 38;
            behavior.BrainParameters.NumStackedVectorObservations = 1;
            behavior.BrainParameters.ActionSpec = ActionSpec.MakeContinuous(8);
            behavior.BehaviorType = BehaviorType.Default;
        }

        private static GameObject ImportPanda(Transform parent)
        {
            string absolutePath = Path.GetFullPath(Path.Combine(Application.dataPath, "../", UrdfPath));
            if (!File.Exists(absolutePath)) return null;

            Selection.activeGameObject = parent.gameObject;
            ImportSettings settings = new()
            {
                chosenAxis = ImportSettings.axisType.yAxis,
                convexMethod = ImportSettings.convexDecomposer.unity,
                OverwriteExistingPrefabs = true
            };

            IEnumerator<GameObject> importer = UrdfRobotExtensions.Create(absolutePath, settings, false, false);
            GameObject robot = null;
            while (importer.MoveNext())
            {
                if (importer.Current != null) robot = importer.Current;
            }
            if (robot != null) robot.transform.SetParent(parent, true);
            return robot;
        }

        private static void CreateLighting()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.72f);
            GameObject lightObject = new("Directional Light");
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            lightObject.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
        }

        private static void CreateCamera(Transform parent)
        {
            GameObject cameraObject = new("Training Camera");
            cameraObject.transform.SetParent(parent);
            cameraObject.transform.position = new Vector3(1.25f, 0.92f, -1.18f);
            cameraObject.transform.LookAt(new Vector3(0.08f, 0.36f, 0.36f));
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.fieldOfView = 52f;
            cameraObject.AddComponent<AudioListener>();
        }

        private static void CreateTable(Transform parent)
        {
            GameObject table = GameObject.CreatePrimitive(PrimitiveType.Cube);
            table.name = "WorkTable";
            table.transform.SetParent(parent);
            table.transform.localPosition = new Vector3(0f, 0f, 0.38f);
            table.transform.localScale = new Vector3(1.4f, 0.1f, 1.2f);
            table.GetComponent<Renderer>().sharedMaterial = CreateMaterial(
                "TableMaterial", new Color(0.12f, 0.16f, 0.21f), 0.05f, 0.42f);
        }

        private static Rigidbody CreateTaskObject(Transform parent)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "PickObject";
            cube.transform.SetParent(parent);
            cube.transform.localScale = Vector3.one * 0.05f;
            cube.transform.localPosition = new Vector3(0.15f, 0.075f, 0.5f);
            cube.GetComponent<Renderer>().sharedMaterial = CreateMaterial(
                "ObjectMaterial", new Color(1.0f, 0.42f, 0.12f), 0.0f, 0.55f);
            Rigidbody body = cube.AddComponent<Rigidbody>();
            body.mass = 0.08f;
            body.linearDamping = 0.05f;
            body.angularDamping = 0.05f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            return body;
        }

        private static Transform CreateTarget(Transform parent)
        {
            GameObject target = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            target.name = "PlacementTarget";
            target.transform.SetParent(parent);
            target.transform.localScale = new Vector3(0.09f, 0.002f, 0.09f);
            target.transform.localPosition = new Vector3(-0.18f, 0.052f, 0.55f);
            Object.DestroyImmediate(target.GetComponent<Collider>());
            target.GetComponent<Renderer>().sharedMaterial = CreateMaterial(
                "TargetMaterial", new Color(0.04f, 0.9f, 0.72f), 0.0f, 0.85f);
            return target.transform;
        }

        private static Material CreateMaterial(string name, Color color, float metallic = 0f, float smoothness = 0.5f)
        {
            const string directory = "Assets/Materials";
            Directory.CreateDirectory(directory);
            string path = $"{directory}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
            {
                material.color = color;
                material.SetFloat("_Metallic", metallic);
                material.SetFloat("_Smoothness", smoothness);
                EditorUtility.SetDirty(material);
                return material;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            material = new Material(shader) { name = name, color = color };
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static ArticulationBody[] FindBodies(Transform root, params string[] names)
        {
            ArticulationBody[] bodies = new ArticulationBody[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                Transform link = FindDeep(root, names[i]);
                if (link == null || !link.TryGetComponent(out bodies[i]))
                    throw new MissingReferenceException($"Missing articulation body: {names[i]}");
            }
            return bodies;
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            foreach (Transform child in parent)
            {
                Transform result = FindDeep(child, name);
                if (result != null) return result;
            }
            return null;
        }
    }
}
