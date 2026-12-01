using Games.Rebuilt.Components;
using Games.Rebuilt.Robots;
using MoSimLib;
using RobotFramework.Components;
using RobotFramework.Controllers.PidSystems;
using UnityEngine;

public class MustangRobotics : RebuiltRobotBase
{
    // Joints and rollers: add serialized GenericJoint / RollerGroup references here.

    // PIDs: add serialized PidConstants here.

    // Interpolations: add serialized RebuiltInterpolation references here.

    // Mechanism values: add serialized angles, distances, and speeds here.

    // Runtime state: add target positions, toggles, and the auto-aim controller here.
    
    [Header("Rollers")]
    [SerializeField] private RollerGroup intakeRollers;
    [SerializeField] private RollerGroup intakeReverseRollers;
    [SerializeField] private RollerGroup indexerRollers;
    [SerializeField] private RollerGroup launcherRollers;
    [SerializeField] private RollerGroup launcherReverseRollers;

    protected override void Init()
    {
        // TODO: Set initial PIDs, targets, and toggles; initialize interpolation maps.

        Scheduler.AddSubsystems(Intake, Hopper, Shooter, HandleAutoAim, Climber);
        Scheduler.AddProtectedSystem(UpdateJoints);
        Scheduler.AddLateRecursive(UpdatePids);
    }

    private void UpdatePids()
    {
        // TODO: Update each joint's PID constants for live tuning.
    }

    private void Climber()
    {
        // TODO: Read ClimbAction and choose the climber target.
    }

    private void Intake()
    {
        // TODO: Read IntakeAction / StowAction and control deployment and rollers.
        // Call WobbleIntake() here if the mechanism supports it.

        if (!IntakeAction) {
            intakeRollers.Stop();
            intakeReverseRollers.Stop();
        }
    }

    private void Hopper()
    {
        // TODO: Choose the hopper target and indexer behavior.
        
        if (WantsToShoot())
        {
            // Optionally also check: && launcherRollers.AtSpeed()
            // If you leave this empty, indexerRollers will run at its Inspector RPM.
            // Or call indexerRollers.SetRpm(indexerRpm);
        }
        else
        {
            indexerRollers.Stop(); // or indexerRollers.FlipRpm() to hold fuel back
        }
    }

    private void HandleAutoAim()
    {
        // TODO: Select hub / pass targeting and request auto-aim.
    }

    private void Shooter()
    {
        // TODO: Gate feeding on shooting inputs and alignment; set flywheel / hood targets.
        // Call SetInterpMap() when selecting the shot's interpolation maps.
        
        if (!WantsToShoot())
        {
            launcherRollers.Stop(); // or launcherRollers.SetRpm(0);
            return;
        }

        if (ManualShoot)
        {
            launcherRollers.SetRpm(2400f); // fixed manual shot RPM (like CompetitiveConcept line 182)
        }
        // Otherwise let it run at Inspector RPM, or use FlyWheelInterpolation.Interpolate()
        // like CompetitiveConcept lines 169-174
        
        
    }

    private void SetInterpMap()
    {
        // TODO: Select the hub / pass maps for the flywheel and hood.
    }

    private void UpdateJoints()
    {
        // TODO: Apply the target positions chosen by the subsystems to the joints.
    }

    private void WobbleIntake()
    {
        // TODO: Adjust the intake target to clear a jam or agitate fuel.
    }
    
    private bool WantsToShoot()
    {
        return OuttakeAction || AutoPass || ManualShoot;
    }
}
