# Experiment plan and effective iteration

1. Validate that reaching uses a physically reachable gripper condition.
2. Train reach before grasp and lift.
3. Record real milestone outcomes rather than interpreting reward as success.
4. Train grasp/lift with a partial pre-grasp start-state curriculum.
5. Train transport and release using progressively easier target distances.
6. Train release/settle from above-target starts.
7. Reduce curriculum assistance and select a more conservative checkpoint.

## Final recorded results

- v13 lift curriculum: 53.8% lift success.
- v17 release curriculum: 33.1% stable placement.
- v18 reduced-assistance training: 18.6% stable placement over 1,000 episodes.

The v17 and v18 results used different curriculum assistance probabilities and
are not presented as equivalent deployment evaluations. A fully unassisted,
multi-seed evaluation remains a stated limitation.
