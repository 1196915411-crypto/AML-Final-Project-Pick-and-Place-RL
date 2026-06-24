using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using UnityEngine;

namespace RLPickPlace
{
    /// <summary>
    /// PPO agent for approach, bilateral grasp, transport, placement and release.
    /// Observations use workspace-relative coordinates so that the policy generalises
    /// across randomised object and target positions.
    /// </summary>
    public sealed class PickPlaceAgent : Agent
    {
        [Header("Robot and task references")]
        [SerializeField] private RobotArmController arm;
        [SerializeField] private GraspController grasp;
        [SerializeField] private Transform workspaceOrigin;
        [SerializeField] private Transform endEffector;
        [SerializeField] private Rigidbody taskObject;
        [SerializeField] private Transform target;
        [SerializeField] private EpisodeMetricsRecorder metrics;

        [Header("Reset randomisation")]
        [SerializeField] private Vector2 objectXRange = new(-0.25f, 0.25f);
        [SerializeField] private Vector2 objectZRange = new(0.35f, 0.65f);
        [SerializeField] private Vector2 targetXRange = new(-0.3f, 0.3f);
        [SerializeField] private Vector2 targetZRange = new(0.3f, 0.7f);
        [SerializeField] private float tableHeight = 0.05f;
        [SerializeField] private float objectHalfHeight = 0.025f;
        [SerializeField] private float[] homeJointTargets = { 0f, -35f, 0f, -110f, 0f, 75f, 45f };

        [Header("Success and safety")]
        [SerializeField] private float graspDistance = 0.12f;
        [SerializeField] private float liftHeight = 0.14f;
        [SerializeField] private float placementRadius = 0.15f;
        [SerializeField] private float placementHeightTolerance = 0.06f;
        [SerializeField] private float fallHeight = -0.05f;

        private Vector3 previousEndToObject;
        private Vector3 previousObjectToTarget;
        private float previousObjectHeight;
        private bool graspRewardIssued;
        private bool liftRewardIssued;
        private bool transportRewardIssued;
        private bool reachMilestoneIssued;
        private bool closeAttemptRewardIssued;
        private bool releaseRewardIssued;
        private bool everGrasped;
        private int stablePlacementSteps;
        private float minimumEndEffectorDistance;
        private float maximumObjectHeight;
        private int curriculumStage;
        private int episodeNumber;
        private bool episodeActive;
        private int episodeStepCounter;
        private float trackedEpisodeReward;

        public void Configure(RobotArmController controller, GraspController graspController,
            Transform origin, Transform tool, Rigidbody objectBody, Transform placementTarget,
            EpisodeMetricsRecorder metricsRecorder)
        {
            arm = controller;
            grasp = graspController;
            workspaceOrigin = origin;
            endEffector = tool;
            taskObject = objectBody;
            target = placementTarget;
            metrics = metricsRecorder;
        }

        public override void OnEpisodeBegin()
        {
            if (episodeActive)
                RecordEpisode(false, "timeout");
            episodeNumber++;
            episodeActive = true;
            episodeStepCounter = 0;
            trackedEpisodeReward = 0f;
            curriculumStage = Mathf.RoundToInt(
                Academy.Instance.EnvironmentParameters.GetWithDefault("curriculum_stage", 2f));
            MaxStep = curriculumStage == 0 ? 700 : curriculumStage == 1 ? 1200 : 2000;
            grasp.Release();
            arm.ResetToTargets(homeJointTargets);

            Vector3 origin = workspaceOrigin.position;
            Vector3 objectPosition;
            Vector3 targetPosition;
            Vector2 activeObjectXRange = curriculumStage <= 1
                ? new Vector2(-0.14f, 0.14f)
                : objectXRange;
            Vector2 activeObjectZRange = curriculumStage <= 1
                ? new Vector2(0.35f, 0.48f)
                : objectZRange;
            do
            {
                objectPosition = origin + new Vector3(
                    Random.Range(activeObjectXRange.x, activeObjectXRange.y),
                    tableHeight + objectHalfHeight,
                    Random.Range(activeObjectZRange.x, activeObjectZRange.y));
                targetPosition = origin + new Vector3(
                    Random.Range(targetXRange.x, targetXRange.y),
                    tableHeight + 0.002f,
                    Random.Range(targetZRange.x, targetZRange.y));
            } while (Vector3.Distance(objectPosition, targetPosition) < 0.25f);

            if (curriculumStage >= 2)
            {
                const float minimumTransportDistance = 0.12f;
                for (int attempt = 0; attempt < 50; attempt++)
                {
                    targetPosition = origin + new Vector3(
                        Random.Range(targetXRange.x, targetXRange.y),
                        tableHeight + 0.002f,
                        Random.Range(targetZRange.x, targetZRange.y));
                    float horizontalDistance = Vector2.Distance(
                        new Vector2(objectPosition.x, objectPosition.z),
                        new Vector2(targetPosition.x, targetPosition.z));
                    if (horizontalDistance >= minimumTransportDistance &&
                        horizontalDistance <= 0.18f)
                        break;
                }
            }

            taskObject.transform.SetPositionAndRotation(objectPosition,
                Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            taskObject.linearVelocity = Vector3.zero;
            taskObject.angularVelocity = Vector3.zero;
            target.position = targetPosition;

            // Start-state curriculum: Stage 1 learns lifting from a stable grasp;
            // Stage 2 occasionally starts grasped so transport/release can be learned
            // before all phases are chained. Evaluation uses separate unassisted runs.
            float assistedStartProbability = curriculumStage == 1 ? 0.5f :
                                             curriculumStage == 2 ? 0.15f : 0f;
            if (Random.value < assistedStartProbability)
            {
                taskObject.transform.position = grasp.TrainingGraspPosition;
                grasp.ForceTrainingGrasp();
            }

            // Release-and-settle curriculum for the final phase. Some Stage 2
            // episodes begin with the object already held above the target.
            bool releaseCurriculumStart = curriculumStage == 2 && Random.value < 0.20f;
            if (releaseCurriculumStart)
            {
                Vector3 aboveTarget = target.position +
                    new Vector3(0f, liftHeight + objectHalfHeight, 0f);
                taskObject.transform.position = aboveTarget;
                grasp.ForceTrainingGrasp();
            }

            previousEndToObject = taskObject.position - grasp.EffectiveGraspPosition;
            previousObjectToTarget = target.position - taskObject.position;
            previousObjectHeight = taskObject.position.y;
            graspRewardIssued = releaseCurriculumStart;
            liftRewardIssued = releaseCurriculumStart;
            transportRewardIssued = releaseCurriculumStart;
            reachMilestoneIssued = false;
            closeAttemptRewardIssued = false;
            releaseRewardIssued = false;
            everGrasped = releaseCurriculumStart;
            stablePlacementSteps = 0;
            minimumEndEffectorDistance = grasp.GraspProximityDistance;
            maximumObjectHeight = taskObject.position.y;
        }

        public override void CollectObservations(VectorSensor sensor)
        {
            arm.AddJointObservations(value => sensor.AddObservation(value));

            Vector3 origin = workspaceOrigin.position;
            Vector3 graspPosition = grasp.EffectiveGraspPosition;
            sensor.AddObservation((graspPosition - origin) / 1.0f);
            sensor.AddObservation(endEffector.GetComponentInParent<ArticulationBody>()?.linearVelocity / 2f ?? Vector3.zero);
            sensor.AddObservation((taskObject.position - graspPosition) / 1.0f);
            sensor.AddObservation((target.position - graspPosition) / 1.0f);
            sensor.AddObservation((target.position - taskObject.position) / 1.0f);
            sensor.AddObservation(taskObject.linearVelocity / 2f);
            sensor.AddObservation(taskObject.angularVelocity / 5f);
            sensor.AddObservation(grasp.IsGrasping ? 1f : 0f);
            sensor.AddObservation(GetTaskPhase() / 3f);
            sensor.AddObservation(curriculumStage / 2f);
        }

        public override void OnActionReceived(ActionBuffers actionBuffers)
        {
            episodeStepCounter++;
            var continuous = actionBuffers.ContinuousActions;
            arm.ApplyActions(continuous, Time.fixedDeltaTime);

            Vector3 endToObject = taskObject.position - grasp.EffectiveGraspPosition;
            float graspProximity = grasp.GraspProximityDistance;
            Vector3 objectToTarget = target.position - taskObject.position;
            float objectHeight = taskObject.position.y;
            minimumEndEffectorDistance = Mathf.Min(minimumEndEffectorDistance, graspProximity);
            maximumObjectHeight = Mathf.Max(maximumObjectHeight, objectHeight);

            // The imported URDF grasp target is offset from the physical finger contact
            // geometry. Reach succeeds only when the real gripper can actually grasp:
            // bilateral collider contact or the same assisted range used by grasping.
            if (curriculumStage == 0 && grasp.IsWithinGraspRange)
            {
                AddTaskReward(5f);
                FinishEpisode(true, "reach_success");
                return;
            }

            // Potential-based shaping telescopes over the episode and cannot be farmed
            // by remaining near the object or target.
            if (!grasp.IsGrasping)
            {
                AddTaskReward(2.5f * (previousEndToObject.magnitude - endToObject.magnitude));
                if (!reachMilestoneIssued && endToObject.magnitude <= graspDistance * 1.3f)
                {
                    AddTaskReward(0.35f);
                    reachMilestoneIssued = true;
                }
                if (endToObject.magnitude <= graspDistance * 1.3f && continuous.Length > arm.ArmJointCount)
                {
                    float closeCommand = Mathf.Max(0f, -continuous[arm.ArmJointCount]);
                    if (!closeAttemptRewardIssued && closeCommand >= 0.5f)
                    {
                        AddTaskReward(0.25f);
                        closeAttemptRewardIssued = true;
                    }
                }
            }
            else if (curriculumStage >= 2)
            {
                AddTaskReward(4.0f * (previousObjectToTarget.magnitude - objectToTarget.magnitude));
            }

            if (grasp.IsGrasping && !graspRewardIssued)
            {
                AddTaskReward(1.0f);
                graspRewardIssued = true;
                everGrasped = true;
            }

            if (grasp.IsGrasping)
                AddTaskReward(3.0f * (objectHeight - previousObjectHeight));

            float requiredLiftHeight = curriculumStage == 1 ? 0.08f : liftHeight;
            if (grasp.IsGrasping && !liftRewardIssued && objectHeight >= tableHeight + requiredLiftHeight)
            {
                AddTaskReward(2.0f);
                liftRewardIssued = true;
                if (curriculumStage == 1)
                {
                    AddTaskReward(5f);
                    FinishEpisode(true, "grasp_lift_success");
                    return;
                }
            }

            float horizontalError = Vector2.Distance(
                new Vector2(taskObject.position.x, taskObject.position.z),
                new Vector2(target.position.x, target.position.z));
            bool placed = horizontalError <= placementRadius &&
                          Mathf.Abs(taskObject.position.y - (tableHeight + objectHalfHeight)) <= placementHeightTolerance;
            bool deliveredToTarget = curriculumStage >= 2 &&
                                     graspRewardIssued &&
                                     liftRewardIssued &&
                                     horizontalError <= placementRadius &&
                                     objectHeight >= tableHeight + objectHalfHeight;
            if (deliveredToTarget && grasp.IsGrasping && !transportRewardIssued)
            {
                AddTaskReward(4f);
                transportRewardIssued = true;
            }

            if (transportRewardIssued && !grasp.IsGrasping && !releaseRewardIssued)
            {
                AddTaskReward(1f);
                releaseRewardIssued = true;
            }

            bool stablePlacement = placed && graspRewardIssued && liftRewardIssued &&
                                   transportRewardIssued && !grasp.IsGrasping &&
                                   taskObject.linearVelocity.magnitude < 0.10f &&
                                   taskObject.angularVelocity.magnitude < 0.50f;
            stablePlacementSteps = stablePlacement ? stablePlacementSteps + 1 : 0;
            if (stablePlacementSteps >= 25)
            {
                AddTaskReward(6f);
                FinishEpisode(true, "placement_success");
                return;
            }

            float actionEnergy = 0f;
            for (int i = 0; i < continuous.Length; i++) actionEnergy += continuous[i] * continuous[i];
            AddTaskReward(-0.0002f - 0.00002f * actionEnergy);

            if (taskObject.position.y < workspaceOrigin.position.y + fallHeight)
            {
                AddTaskReward(-1f);
                FinishEpisode(false, "object_fell");
                return;
            }

            previousEndToObject = endToObject;
            previousObjectToTarget = objectToTarget;
            previousObjectHeight = objectHeight;
        }

        private int GetTaskPhase()
        {
            if (!grasp.IsGrasping)
                return grasp.IsWithinGraspRange ? 1 : 0;
            return taskObject.position.y >= tableHeight + liftHeight ? 3 : 2;
        }

        private void FinishEpisode(bool success, string outcome)
        {
            RecordEpisode(success, outcome);
            episodeActive = false;
            EndEpisode();
        }

        private void AddTaskReward(float reward)
        {
            trackedEpisodeReward += reward;
            AddReward(reward);
        }

        private void RecordEpisode(bool success, string outcome)
        {
            if (metrics == null || taskObject == null || target == null) return;
            metrics.Record(episodeNumber, curriculumStage, success, outcome,
                episodeStepCounter, trackedEpisodeReward, Vector3.Distance(taskObject.position, target.position),
                minimumEndEffectorDistance, maximumObjectHeight, everGrasped,
                liftRewardIssued, transportRewardIssued, releaseRewardIssued, stablePlacementSteps);
        }

        public override void Heuristic(in ActionBuffers actionsOut)
        {
            var actions = actionsOut.ContinuousActions;
            for (int i = 0; i < actions.Length; i++) actions[i] = 0f;
        }
    }
}
