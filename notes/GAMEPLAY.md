# Simulation model

Read out of the decompiled `Main.cs` / `Job.cs`. These are the semantics a port
has to reproduce to *feel* like the original. Most of them you would never
arrive at by playing the game and guessing.

## The tick

`Main.FixedUpdate()` drives everything. Effective delta:

```
dt = Time.deltaTime
   * GLOBAL_GAME_SPEED_MODIFIER      // from CONSTANTS.asset (ships as 1)
   * runtimeSpeedModifier            // 1 by default
   * GetTotalSpeedBoostMultiplier()  // SPEED_BOOST_FACTOR = 1.5 when boosting
```

Prestige multipliers are separate: `PRESTIGE_SPEED_BOOST_FACTOR = 0.05`,
`PRESTIGE_BONUS_SPEED_BOOST_FACTOR = 0.01`.

## ⚠️ Jobs tick in random order, every frame

```csharp
bool[] array = new bool[jobs.Count];
while (num2 < jobs.Count) {
    int num3 = UnityEngine.Random.Range(0, array.Length);
    if (!array[num3]) { jobs[num3].DoJob(deltaTime, ...); ... }
}
```

A rejection-sampled shuffle: each frame every job runs exactly once, but in a
**random order**. This is not cosmetic. When two jobs compete for a scarce
input, *whoever ticks first eats it*. Iterating the job list in order — the
obvious way to write this — produces systematically different behavior under
scarcity: the same job always wins. The randomness is what makes contention
feel like contention.

Any port must shuffle per tick.

## Two production modes

- **Manual** — discrete. `CanDoJob` gates on `AtCap` / `InsufficientResources` /
  `AlreadyInProgress`; a started job accumulates `time` until it completes.
- **Automated** — continuous. Consumes `requirement.Quantity * dt * automationModifier * workerEffect`
  per tick, i.e. inputs drain smoothly rather than in lumps.

`AutomationResourceRequirement` rounds to 2 decimals (`Math.Round(x, 2)`).

`CanAutomateJob` throttles against resource caps: if a requirement would exceed
its cap in one step it scales the step by `1/ratio * 0.999` — a deliberate
undershoot to avoid overshooting the cap.

## `Worker` is special-cased everywhere

Every read of a resource quantity does:

```csharp
float q = (res != ResourceType.Worker) ? collection[res]
                                       : collection[res] + Main.assignedWorkers;
```

Workers assigned to jobs still count toward the Worker total for requirement and
cap checks. Miss this and worker economics silently diverge.

## Offline progression re-simulates; it does not use a formula

`OnApplicationPause(true)` stamps `pausedDateTime` and saves. On resume,
`UpdateJobsForPausedTime()`:

1. `elapsed = now - pausedDateTime`
2. Spend any remaining speed-boost seconds first, at the boosted multiplier.
3. Scale the rest by `GetPrestigeEffect()`.
4. `step = max(0.5, elapsed / 1000)` — so at most ~1000 iterations, and the step
   grows with time away.
5. Loop `DoJob(step, …)` with the **same random job ordering**, `skipSound: true`.
6. Break early if every job stalled in a step (`num5 >= jobs.Count`).

Consequences worth knowing:

- Being away longer means a **coarser** simulation, not just a longer one. Come
  back after a week and the sim runs in ~1000 chunky steps; the result is *not*
  the same as having left it running. This is a real, observable fingerprint.
- The 0.5s floor means short absences are simulated finely.
- The early break is why a fully-stalled factory doesn't burn 1000 iterations.

A port that computes offline gains in closed form will be wrong in exactly the
places players notice — long absences with bottlenecked chains.

## Save state

`MainSaveState` — local disk only, no server. Carries `pausedDateTime`,
`playerTotalTime`, `playerActiveTime`, `speedBoostTimer`,
`speedBoostRechargeTimer`, per-resource `{quantity, capIncreases, lifetimeQuantity}`,
and per-job `{workers, time, jobStarted, manualJobStart, mode, upgrades, moduleStates}`.

## Custom shaders carry the look

15 hand-written shaders, not Unity built-ins: `Unlit/CircularTimerShader`,
`Unlit/ProgressBarShader`, `Unlit/FillTimerShader`, `Unlit/StaticShader`,
`Unlit/FlipTextShader`, `Unlit/JobLightShader`, `Unlit/BoostButtonShader`,
`Unlit/EndBattleMosaic`, `Unlit/TitleLightHaloShader`, `UI/Fast-Default`, …

They survive a Unity upgrade (old Cg, built-in render pipeline). In a web port
each one is a bespoke canvas/WebGL/CSS effect to rebuild. This is a meaningful
chunk of the "feels like the game" budget, and it argues for the Unity road.
