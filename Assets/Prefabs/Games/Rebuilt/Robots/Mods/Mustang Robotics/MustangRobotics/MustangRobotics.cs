using Games.Rebuilt.Components;
using Games.Rebuilt.Robots;
using MoSimLib;
using RobotFramework.Components;
using RobotFramework.Controllers.PidSystems;
using UnityEngine;
using RobotFramework.Enums;
using MoSimCore.BaseClasses.GameManagement;
using MoSimCore.Enums;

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
    
    [Header("Joints")]
    [SerializeField] private GenericJoint intakeJoint;

    [Header("PIDs")]
    [SerializeField] private PidConstants intakePidConstants;

    [Header("Mechanism Values")]
    [SerializeField] private float intakeStowedAngle = -120f; // matches prefab start rotation
    [SerializeField] private float intakeDeployedAngle = 0f;  // original Unity down pose
    [SerializeField] private float intakeLaunchAngle = -90f;
    [SerializeField] private float intakeLaunchRampSpeed = 32f; 
    [SerializeField] private float intakeRpm = -5000f;
    
    [Header("Shoot On The Move")]
    [SerializeField] private SOTMSettings sotmSettings = new()
    {
        timeOfFlight = 0.85f,
        velocityDampeningValue = 0f,
        shootingDriveMultiplier = 0.55f
    };
    [Tooltip("Optional distance-to-TOF table (meters -> seconds). Leave empty to use sotmSettings.timeOfFlight.")]
    [SerializeField] private RebuiltInterpolation tofInterpolation;
    [SerializeField] private float minHubShotDistance = 2.436f;

    [Header("Shot Readiness")]
    private bool _isFeeding;
    [SerializeField] private float aimTolerance = 4f;
    [SerializeField] private float aimHoldTolerance = 8f;

    private Rigidbody _rb;

    private float _targetIntakeAngle;
    private bool _intakeDeployed;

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

        _rb = GetComponent<Rigidbody>();

        if (tofInterpolation != null && tofInterpolation.interpolationMap != null && tofInterpolation.interpolationMap.Length > 0)
        {
            tofInterpolation.Initialize(this);
        }

// Put HandleAutoAim and Shooter BEFORE Hopper so Hopper reads this frame's compensated target & error.
        Scheduler.AddSubsystems(Intake, HandleAutoAim, Shooter, Hopper, Climber);
        Scheduler.AddProtectedSystem(UpdateJoints, UpdateDriveSpeed);
        Scheduler.AddLateRecursive(UpdatePids);
        
        intakeJoint.SetPid(intakePidConstants);
        _targetIntakeAngle = intakeStowedAngle;
        _intakeDeployed = false;
        
    }

    private void UpdatePids()
    {
        // TODO: Update each joint's PID constants for live tuning.
        intakeJoint.UpdatePid(intakePidConstants);
    }

    private void Climber()
    {
        // TODO: Read ClimbAction and choose the climber target.
    }

    private void Intake()
    {
        // TODO: Read IntakeAction / StowAction and control deployment and rollers.
        // Call WobbleIntake() here if the mechanism supports it.

        if (!_intakeDeployed)
        {
            _intakeDeployed = true;
            _targetIntakeAngle = intakeDeployedAngle;
        }

        if (StowAction)
        {
            _targetIntakeAngle = intakeStowedAngle;
            intakeRollers.Stop();
            intakeReverseRollers.Stop();
        }
        else if (IntakeAction)
        {
            // Intake button always drops intake down and runs full speed (even if launching)
            _targetIntakeAngle = intakeDeployedAngle;
            intakeRollers.SetRpm(intakeRpm);
            intakeReverseRollers.SetRpm(-intakeRpm);
        }
        else if (WantsToShoot())
        {
            // Real robot AutoLaunchDrive behavior: run intake at 30% and ramp up while feeding
            intakeRollers.SetRpm(intakeRpm * 0.3f);
            intakeReverseRollers.SetRpm(-intakeRpm * 0.3f);

            if (_isFeeding)
            {
                _targetIntakeAngle = Mathf.MoveTowards(
                    _targetIntakeAngle,
                    intakeLaunchAngle,
                    intakeLaunchRampSpeed * Time.fixedDeltaTime
                );
            }
        }
        else
        {
            // Drop back down after shooting and stop rollers
            _targetIntakeAngle = intakeDeployedAngle;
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
            // keep your existing indexerRollers.SetRpm(...) call here
            return;
        }

        bool isPass = IsPassShot();
        bool farEnough = isPass || flywheelInterpolation.Distance > minHubShotDistance;
        float aimErr = _aim == null ? 0f : Mathf.Abs(_aim.GetRotationError());
        bool atSpeed = launcherRollers.AtSpeed(); // true for InteractionRoller; also supports PvffController/Flywheel

        if (!_isFeeding)
        {
            if (aimErr <= aimTolerance && farEnough && atSpeed)
                _isFeeding = true;
        }
        else
        {
            if (aimErr > aimHoldTolerance || !farEnough)
                _isFeeding = false;
        }

        if (_isFeeding)
        {
            // keep your existing indexerRollers.SetRpm(...) call here
        }
        else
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

        if (!WantsToShoot())
        {
            _isFeeding = false;
            launcherRollers.Stop();
            launcherReverseRollers.Stop();
            indexerRollers.Stop();
            return;
        }

        if (ManualShoot)
        {
            launcherRollers.SetRpm(3000f);
            launcherReverseRollers.SetRpm(-3000f);
            return;
        }

        Vector3 virtualTarget = GetCompensatedTarget(out _);
        flywheelInterpolation.SetCustomTarget(virtualTarget);

        float shooterSpeed = flywheelInterpolation.Interpolate();
        launcherRollers.SetRpm(shooterSpeed / 1.5f);
        launcherReverseRollers.SetRpm(-shooterSpeed / 1.5f);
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
        if (BaseGameManager.Instance == null || BaseGameManager.Instance.IsResetting || BaseGameManager.Instance.RobotState == RobotState.Disabled)
            return;
        
        if (intakeJoint == null || intakeJoint.GetRigidbody().Value == null) return;
        intakeJoint.SetTargetAngle(_targetIntakeAngle).withAxis(JointAxis.Z);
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
    
    private bool IsPassShot() => AutoPass || (OuttakeAction && !InAllianceZone());

private Vector3 GetBaseTarget(out bool isPass)
{
    isPass = IsPassShot();
    if (isPass)
        flywheelInterpolation.SetPassMapClosest();
    else
        flywheelInterpolation.SetDefaultMap(DefaultMap.Hub);

    return flywheelInterpolation.GetCurrentTarget();
}

private float GetTimeOfFlight(float distance)
{
    if (tofInterpolation != null && tofInterpolation.interpolationMap != null && tofInterpolation.interpolationMap.Length > 0)
        return Mathf.Max(0f, tofInterpolation.Interpolate(distance));

    return Mathf.Max(0f, sotmSettings.timeOfFlight);
}

private Vector3 GetCompensatedTarget(out bool isPass)
{
    Vector3 baseTarget = GetBaseTarget(out isPass);
    if (_rb == null) return baseTarget;

    Vector3 fieldVel = _rb.velocity;
    fieldVel.y = 0f;

    Vector3 virtualTarget = baseTarget;
    // 2-pass solve so TOF tracks the compensated distance
    for (int i = 0; i < 2; i++)
    {
        float dist = Vector3.Distance(
            flywheelInterpolation.transformOverride == null ? transform.position : flywheelInterpolation.transformOverride.position,
            virtualTarget);
        virtualTarget = baseTarget - fieldVel * GetTimeOfFlight(dist);
    }

    return virtualTarget;
}

private void HandleAutoAim()
{
    if (_aim == null) return;

    if (!OuttakeAction && !AutoPass) return;

    Vector3 virtualTarget = GetCompensatedTarget(out _);
    _aim.SetCustomTarget(virtualTarget);

    Transform aimOrigin = _aim.rotationReference != null ? _aim.rotationReference : transform;
    float dx = virtualTarget.x - aimOrigin.position.x;
    float dz = virtualTarget.z - aimOrigin.position.z;
    float distSq = dx * dx + dz * dz;

    float targetAngleDeg = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
    float ffDegPerSec = 0f;
    if (_rb != null && distSq > 0.01f)
    {
        Vector3 v = _rb.velocity;
        ffDegPerSec = ((dx * v.z - dz * v.x) / distSq) * Mathf.Rad2Deg;
    }

    _aim.Aim(targetAngleDeg, ffDegPerSec);
}

private void UpdateDriveSpeed()
{
    if (DriveController == null) return;
    bool slowForShot = WantsToShoot() && !ManualShoot;
    DriveController.SetDriveMp(slowForShot ? sotmSettings.shootingDriveMultiplier : 1f);
}

}
