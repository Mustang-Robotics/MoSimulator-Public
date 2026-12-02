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
    
    [Header("Interpolations")]
    [SerializeField] private RebuiltInterpolation flywheelInterpolation;
    
    [Header("Shot Readiness")]
    private bool _isFeeding;
    [SerializeField] private float aimTolerance = 4f;

    private RebuiltAutoAimController _aim;

    protected override void Init()
    {
        // TODO: Set initial PIDs, targets, and toggles; initialize interpolation maps.
        
        _aim = GetComponent<RebuiltAutoAimController>();
        if (flywheelInterpolation == null || flywheelInterpolation.interpolationMap == null || flywheelInterpolation.interpolationMap.Length == 0)
        {
            flywheelInterpolation = new RebuiltInterpolation(this, new DistanceValue[]
            {
                new() { distance = 1.000f, value = 1500f },
                new() { distance = 2.436f, value = 2700f },
                new() { distance = 2.516f, value = 2700f },
                new() { distance = 2.726f, value = 2700f },
                new() { distance = 2.876f, value = 2900f },
                new() { distance = 3.006f, value = 3000f },
                new() { distance = 3.306f, value = 3050f },
                new() { distance = 3.456f, value = 3100f },
                new() { distance = 3.676f, value = 3150f },
                new() { distance = 3.930f, value = 3300f },
                new() { distance = 4.056f, value = 3250f },
                new() { distance = 4.380f, value = 3600f },
                new() { distance = 4.710f, value = 3900f },
                new() { distance = 4.980f, value = 4500f },
                new() { distance = 5.130f, value = 4700f },
            });
        }

        flywheelInterpolation.Initialize(this);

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
        if (!WantsToShoot())
        {
            _isFeeding = false;
            indexerRollers.Stop();
            return;
        }

        if (ManualShoot)
        {
            _isFeeding = true;
            return;
        }

        bool aligned = _aim == null || Mathf.Abs(_aim.GetRotationError()) <= aimTolerance;
        bool farEnough = AutoPass || !InAllianceZone() || flywheelInterpolation.Distance > 2.436f;

        _isFeeding = aligned && farEnough;
        if (!_isFeeding)
        {
            indexerRollers.Stop();
        }
    }

    private void HandleAutoAim()
    {
        // TODO: Select hub / pass targeting and request auto-aim.
        
        if (_aim == null) return;

        if (OuttakeAction && InAllianceZone())
        {
            _aim.SetDefaultMap(DefaultMap.Hub);
            _aim.Aim();
        }
        else if ((OuttakeAction && !InAllianceZone()) || AutoPass)
        {
            _aim.SetPassMapClosest();
            _aim.Aim();
        }
    }

    private void Shooter()
    {
        // TODO: Gate feeding on shooting inputs and alignment; set flywheel / hood targets.
        // Call SetInterpMap() when selecting the shot's interpolation maps.

        SetInterpMap();

        if (ManualShoot)
        {
            launcherRollers.SetRpm(3000f);
        }
        else if (OuttakeAction || AutoPass)
        {
            float shooterSpeed = flywheelInterpolation.Interpolate();
            launcherRollers.SetRpm(shooterSpeed/1.5f);
            launcherReverseRollers.SetRpm(-shooterSpeed/1.5f);
        }
        
        
    }

    private void SetInterpMap()
    {
        // TODO: Select the hub / pass maps for the flywheel and hood.
        if (InAllianceZone() && OuttakeAction)
        {
            flywheelInterpolation.SetDefaultMap(DefaultMap.Hub);
        }
        else if ((OuttakeAction && !InAllianceZone()) || AutoPass)
        {
            flywheelInterpolation.SetPassMapClosest();
        }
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
    
    private bool ReadyToFeed()
    {
        if (!WantsToShoot()) return false;
        if (ManualShoot) return true;
        return _aim == null || Mathf.Abs(_aim.GetRotationError()) <= aimTolerance;
    }
}
