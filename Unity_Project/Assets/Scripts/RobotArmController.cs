using System;
using Unity.MLAgents.Actuators;
using UnityEngine;

namespace RLPickPlace
{
    /// <summary>Converts normalized policy actions into safe articulation joint targets.</summary>
    public sealed class RobotArmController : MonoBehaviour
    {
        [SerializeField] private ArticulationBody[] armJoints = Array.Empty<ArticulationBody>();
        [SerializeField] private ArticulationBody[] fingerJoints = Array.Empty<ArticulationBody>();
        [SerializeField] private float armTargetSpeedDegrees = 45f;
        [SerializeField] private float fingerTargetSpeed = 0.025f;
        [SerializeField] private float driveStiffness = 10000f;
        [SerializeField] private float driveDamping = 100f;
        [SerializeField] private float driveForceLimit = 1000f;

        public int ArmJointCount => armJoints.Length;
        public float GripperCommand { get; private set; }

        public void Configure(ArticulationBody[] joints, ArticulationBody[] fingers)
        {
            armJoints = joints ?? Array.Empty<ArticulationBody>();
            fingerJoints = fingers ?? Array.Empty<ArticulationBody>();
            ConfigureDrives();
        }

        private void Awake() => ConfigureDrives();

        private void ConfigureDrives()
        {
            foreach (ArticulationBody joint in armJoints)
            {
                if (joint == null) continue;
                ArticulationDrive drive = joint.xDrive;
                drive.stiffness = driveStiffness;
                drive.damping = driveDamping;
                drive.forceLimit = driveForceLimit;
                joint.xDrive = drive;
            }

            foreach (ArticulationBody finger in fingerJoints)
            {
                if (finger == null) continue;
                ArticulationDrive drive = finger.xDrive;
                drive.stiffness = driveStiffness;
                drive.damping = driveDamping;
                drive.forceLimit = driveForceLimit;
                finger.xDrive = drive;
            }
        }

        public void ApplyActions(ActionSegment<float> actions, float fixedDeltaTime)
        {
            if (actions.Length < armJoints.Length + 1)
                throw new ArgumentException("Policy must provide one action per arm joint plus one gripper action.");

            for (int i = 0; i < armJoints.Length; i++)
            {
                ArticulationBody joint = armJoints[i];
                if (joint == null) continue;
                ArticulationDrive drive = joint.xDrive;
                float change = Mathf.Clamp(actions[i], -1f, 1f) * armTargetSpeedDegrees * fixedDeltaTime;
                drive.target = Mathf.Clamp(drive.target + change, drive.lowerLimit, drive.upperLimit);
                joint.xDrive = drive;
            }

            GripperCommand = Mathf.Clamp(actions[armJoints.Length], -1f, 1f);
            foreach (ArticulationBody finger in fingerJoints)
            {
                if (finger == null) continue;
                ArticulationDrive drive = finger.xDrive;
                float change = GripperCommand * fingerTargetSpeed * fixedDeltaTime;
                drive.target = Mathf.Clamp(drive.target + change, drive.lowerLimit, drive.upperLimit);
                finger.xDrive = drive;
            }
        }

        public void AddJointObservations(Action<float> addObservation)
        {
            foreach (ArticulationBody joint in armJoints)
            {
                if (joint == null || joint.dofCount == 0)
                {
                    addObservation(0f);
                    addObservation(0f);
                    continue;
                }

                ArticulationDrive drive = joint.xDrive;
                float positionDeg = joint.jointPosition[0] * Mathf.Rad2Deg;
                float range = Mathf.Max(1f, drive.upperLimit - drive.lowerLimit);
                addObservation(Mathf.Clamp(((positionDeg - drive.lowerLimit) / range) * 2f - 1f, -1f, 1f));
                addObservation(Mathf.Clamp(joint.jointVelocity[0] / 3f, -1f, 1f));
            }
        }

        public void ResetToTargets(float[] targetsDegrees)
        {
            for (int i = 0; i < armJoints.Length; i++)
            {
                ArticulationBody joint = armJoints[i];
                if (joint == null) continue;
                ArticulationDrive drive = joint.xDrive;
                drive.target = i < targetsDegrees.Length
                    ? Mathf.Clamp(targetsDegrees[i], drive.lowerLimit, drive.upperLimit)
                    : 0f;
                joint.xDrive = drive;
                joint.linearVelocity = Vector3.zero;
                joint.angularVelocity = Vector3.zero;
            }

            foreach (ArticulationBody finger in fingerJoints)
            {
                if (finger == null) continue;
                ArticulationDrive drive = finger.xDrive;
                drive.target = drive.upperLimit;
                finger.xDrive = drive;
            }
            GripperCommand = 1f;
        }
    }
}
