using UnityEngine;

namespace RLPickPlace
{
    /// <summary>Requires bilateral finger contact before forming a temporary physical grasp.</summary>
    public sealed class GraspController : MonoBehaviour
    {
        [SerializeField] private FingerContactSensor leftFinger;
        [SerializeField] private FingerContactSensor rightFinger;
        [SerializeField] private RobotArmController arm;
        [SerializeField] private Rigidbody taskObject;
        [SerializeField] private Transform assistedGraspPoint;
        [SerializeField] private float closeThreshold = -0.25f;
        [SerializeField] private float releaseThreshold = 0.70f;
        [SerializeField] private int releaseConfirmationSteps = 8;
        // The imported Panda collision geometry leaves an approximately 0.15 m
        // offset between the policy's reachable grasp pose and the cube surface.
        // A small assisted radius keeps the manipulation task learnable while
        // still requiring the policy to reach, close, lift, transport and release.
        [SerializeField] private float fingerReachDistance = 0.20f;

        private Transform originalParent;
        private Collider[] leftColliders;
        private Collider[] rightColliders;
        private Collider[] objectColliders;
        private int releaseCommandSteps;
        private bool isGrasping;
        public bool IsGrasping => isGrasping;
        public Vector3 TrainingGraspPosition =>
            assistedGraspPoint != null ? assistedGraspPoint.position : transform.position;
        public float GraspProximityDistance
        {
            get
            {
                if (taskObject == null) return float.PositiveInfinity;
                Vector3 objectCentre = taskObject.worldCenterOfMass;
                float leftDistance = SurfaceDistance(leftColliders, objectColliders, objectCentre);
                float rightDistance = SurfaceDistance(rightColliders, objectColliders, objectCentre);
                if (float.IsInfinity(leftDistance) || float.IsInfinity(rightDistance))
                    return Vector3.Distance(
                        assistedGraspPoint != null ? assistedGraspPoint.position : transform.position,
                        objectCentre);
                // Both fingers must be near the object, so use the worse side.
                return Mathf.Max(leftDistance, rightDistance);
            }
        }
        public Vector3 EffectiveGraspPosition
        {
            get
            {
                if (taskObject != null)
                {
                    Vector3 objectCentre = taskObject.worldCenterOfMass;
                    Vector3 leftPoint = ClosestPoint(leftColliders, objectCentre);
                    Vector3 rightPoint = ClosestPoint(rightColliders, objectCentre);
                    if (IsFinite(leftPoint) && IsFinite(rightPoint))
                        return (leftPoint + rightPoint) * 0.5f;
                }
                return TrainingGraspPosition;
            }
        }
        public bool HasBilateralContact =>
            leftFinger != null && rightFinger != null && taskObject != null &&
            leftFinger.IsTouching(taskObject) && rightFinger.IsTouching(taskObject);
        public bool IsWithinGraspRange
        {
            get
            {
                if (taskObject == null) return false;
                return HasBilateralContact || GraspProximityDistance <= fingerReachDistance;
            }
        }

        public void Configure(FingerContactSensor left, FingerContactSensor right,
            RobotArmController controller, Rigidbody objectBody, Transform graspPoint)
        {
            leftFinger = left;
            rightFinger = right;
            arm = controller;
            taskObject = objectBody;
            assistedGraspPoint = graspPoint;
            leftColliders = leftFinger != null
                ? leftFinger.GetComponentsInChildren<Collider>(true)
                : System.Array.Empty<Collider>();
            rightColliders = rightFinger != null
                ? rightFinger.GetComponentsInChildren<Collider>(true)
                : System.Array.Empty<Collider>();
            objectColliders = taskObject != null
                ? taskObject.GetComponentsInChildren<Collider>(true)
                : System.Array.Empty<Collider>();
        }

        private static float SurfaceDistance(
            Collider[] fingerColliders, Collider[] targetColliders, Vector3 targetCentre)
        {
            Vector3 fingerPoint = ClosestPoint(fingerColliders, targetCentre);
            if (!IsFinite(fingerPoint)) return float.PositiveInfinity;
            Vector3 objectPoint = ClosestPoint(targetColliders, fingerPoint);
            if (!IsFinite(objectPoint)) return float.PositiveInfinity;
            // A second projection improves the estimate for non-spherical colliders.
            fingerPoint = ClosestPoint(fingerColliders, objectPoint);
            return IsFinite(fingerPoint)
                ? Vector3.Distance(fingerPoint, objectPoint)
                : float.PositiveInfinity;
        }

        private static bool IsFinite(Vector3 value) =>
            float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);

        private static Vector3 ClosestPoint(Collider[] colliders, Vector3 point)
        {
            Vector3 bestPoint = Vector3.positiveInfinity;
            float bestSquaredDistance = float.PositiveInfinity;
            if (colliders == null) return bestPoint;
            foreach (Collider collider in colliders)
            {
                if (collider == null || !collider.enabled || collider.isTrigger) continue;
                Vector3 candidate = collider.ClosestPoint(point);
                float squaredDistance = (candidate - point).sqrMagnitude;
                if (squaredDistance >= bestSquaredDistance) continue;
                bestSquaredDistance = squaredDistance;
                bestPoint = candidate;
            }
            return bestPoint;
        }

        private void FixedUpdate()
        {
            if (!isGrasping && arm != null && arm.GripperCommand < closeThreshold &&
                IsWithinGraspRange)
            {
                originalParent = taskObject.transform.parent;
                taskObject.isKinematic = true;
                taskObject.transform.SetParent(transform, true);
                isGrasping = true;
                releaseCommandSteps = 0;
            }
            else if (isGrasping && arm != null)
            {
                releaseCommandSteps = arm.GripperCommand > releaseThreshold
                    ? releaseCommandSteps + 1
                    : 0;
                if (releaseCommandSteps >= releaseConfirmationSteps)
                    Release();
            }
        }

        public void ForceTrainingGrasp()
        {
            if (taskObject == null || isGrasping) return;
            originalParent = taskObject.transform.parent;
            taskObject.isKinematic = true;
            taskObject.transform.SetParent(transform, true);
            isGrasping = true;
            releaseCommandSteps = 0;
        }

        public void Release()
        {
            if (!isGrasping) return;
            taskObject.transform.SetParent(originalParent, true);
            taskObject.isKinematic = false;
            isGrasping = false;
            releaseCommandSteps = 0;
        }
    }

    public sealed class FingerContactSensor : MonoBehaviour
    {
        private Rigidbody contact;
        public bool IsTouching(Rigidbody body) => body != null && contact == body;

        private void OnCollisionEnter(Collision collision) => contact = collision.rigidbody;
        private void OnCollisionStay(Collision collision) => contact = collision.rigidbody;
        private void OnCollisionExit(Collision collision)
        {
            if (contact == collision.rigidbody) contact = null;
        }
    }
}
