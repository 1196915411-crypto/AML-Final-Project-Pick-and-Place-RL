# System architecture

```text
PPO policy
   |
   | 8 continuous actions
   v
PickPlaceAgent
   |-----------------------> RobotArmController
   |                             |
   |                             v
   |                       URDF ArticulationBody joints
   |
   |-----------------------> GraspController
   |                             |
   |                             v
   |                       finger collision sensors
   |
   | observations/rewards
   v
Unity ML-Agents
   |
   v
EpisodeMetricsRecorder ---> per-episode CSV evaluation
```

The Unity scene is `Assets/Scenes/PandaPickPlace.unity`. The scene can be
recreated using `Assets/Editor/PickPlaceSceneBuilder.cs`. The Panda robot is
loaded from `Assets/Robots/FrankaPanda/panda.urdf`.

The environment objects and visual overlays are generated programmatically.
Therefore separate `RewardManager`, `EnvironmentRandomizer`, object prefabs and
target prefabs are not required. Reward and randomisation logic is implemented
inside `PickPlaceAgent.cs`.
