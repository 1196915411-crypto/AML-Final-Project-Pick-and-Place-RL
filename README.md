# Reinforcement Learning Pick-and-Place

Author: Zixun Cai  
Student ID: 23012887

This submission contains a Unity 6 robotic pick-and-place project using a
URDF-imported Franka Panda arm and PPO through Unity ML-Agents.

## Directory structure

```text
Final_Project/
├── README.md
├── Report/
│   ├── final_report.pdf
│   ├── source/
│   └── figures/
│       ├── reward_curve.png
│       ├── success_rate.png
│       ├── simulation_screenshot_01.png
│       └── failure_case_example.png
├── Unity_Project/
│   ├── Assets/
│   ├── Packages/
│   └── ProjectSettings/
├── Training/
│   ├── config/
│   ├── trained_models/
│   ├── logs/training_logs/
│   └── results/
└── Documentation/
    ├── observation_action_reward_design.md
    ├── system_architecture.md
    ├── experiment_plan.md
    └── ai_usage_disclaimer.md
```

## Important implementation mapping

The example submission structure separates reward, randomisation and robot
control into independent scripts. In this project:

- reward and randomisation are implemented in `PickPlaceAgent.cs`;
- robot actuation is implemented in `RobotArmController.cs`;
- grasp/contact logic is implemented in `GraspController.cs`;
- episode evaluation is implemented in `EpisodeMetricsRecorder.cs`;
- reproducible scene construction is implemented in
  `Assets/Editor/PickPlaceSceneBuilder.cs`.

Objects and targets are generated programmatically, so separate object and
target prefabs are not required.

## Open the Unity project

Open `Unity_Project` with Unity 6000.0.77f1. ML-Agents and URDF Importer are
included locally under `Unity_Project/Packages`.

The main scene is:

`Unity_Project/Assets/Scenes/PandaPickPlace.unity`

The robot URDF is:

`Unity_Project/Assets/Robots/FrankaPanda/panda.urdf`

## Final model and results

- Model: `Training/trained_models/PickPlaceAgent.onnx`
- PPO config: `Training/config/ppo_config.yaml`
- Final evaluation: `Training/results/evaluation_summary.md`
- Raw episode logs: `Training/logs/training_logs/`

The report transparently distinguishes curriculum-assisted results from the
reduced-assistance final result.
