using System.Globalization;
using System.IO;
using UnityEngine;

namespace RLPickPlace
{
    /// <summary>Writes reproducible per-episode evaluation data for the report.</summary>
    public sealed class EpisodeMetricsRecorder : MonoBehaviour
    {
        private string csvPath;

        private void Awake()
        {
            string resultsDirectory = Path.GetFullPath(
                Path.Combine(Application.dataPath, "..", "..", "Results", "evaluation"));
            Directory.CreateDirectory(resultsDirectory);
            csvPath = Path.Combine(resultsDirectory, "episodes.csv");
            if (!File.Exists(csvPath))
            {
                File.WriteAllText(csvPath,
                    "timestamp_utc,episode,curriculum_stage,success,outcome,steps,cumulative_reward," +
                    "final_error_m,min_tool_object_distance_m,max_object_height_m,ever_grasped," +
                    "lift_completed,transport_completed,release_completed,stable_steps\n");
            }
        }

        public void Record(int episode, int stage, bool success, string outcome,
            int steps, float cumulativeReward, float finalError, float minimumToolDistance,
            float maximumHeight, bool everGrasped, bool liftCompleted, bool transportCompleted,
            bool releaseCompleted, int stableSteps)
        {
            if (string.IsNullOrEmpty(csvPath)) Awake();
            string line = string.Join(",",
                System.DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                episode.ToString(CultureInfo.InvariantCulture),
                stage.ToString(CultureInfo.InvariantCulture),
                success ? "1" : "0",
                outcome.Replace(',', '_'),
                steps.ToString(CultureInfo.InvariantCulture),
                cumulativeReward.ToString("F6", CultureInfo.InvariantCulture),
                finalError.ToString("F6", CultureInfo.InvariantCulture),
                minimumToolDistance.ToString("F6", CultureInfo.InvariantCulture),
                maximumHeight.ToString("F6", CultureInfo.InvariantCulture),
                everGrasped ? "1" : "0",
                liftCompleted ? "1" : "0",
                transportCompleted ? "1" : "0",
                releaseCompleted ? "1" : "0",
                stableSteps.ToString(CultureInfo.InvariantCulture));
            File.AppendAllText(csvPath, line + "\n");
        }
    }
}
