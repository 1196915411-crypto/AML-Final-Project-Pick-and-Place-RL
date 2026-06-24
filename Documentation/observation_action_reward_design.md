# Observation, action and reward design

## Observation space

`PickPlaceAgent.cs` supplies a 38-dimensional vector containing:

- seven joint positions and seven joint velocities;
- effective gripper position and end-effector velocity;
- object-to-gripper, target-to-gripper and object-to-target vectors;
- object linear and angular velocity;
- grasp state, task phase and curriculum stage.

Relative coordinates were selected so the policy can operate across randomised
object and target positions.

## Action space

The policy outputs eight continuous values in `[-1, 1]`:

- seven incremental Panda joint commands;
- one gripper open/close command.

`RobotArmController.cs` clamps every target to the URDF joint limits.

## Reward design

The reward combines:

- signed progress toward the object;
- one-time reach, grasp and lift rewards;
- signed transport progress toward the target;
- one-time transport and release rewards;
- a terminal reward after stable placement;
- small time/action penalties and a dropped-object penalty.

Success is recorded only after grasp, lift, transport, release and 25
consecutive stable steps inside the target region. Shaped reward is never
counted as task success.
