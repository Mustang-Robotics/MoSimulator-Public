using Games.Rebuilt.Components;
using Games.Rebuilt.LEDs;
using Games.Rebuilt.Robots;
using MoSimCore.BaseClasses.GameManagement;
using MoSimCore.Enums;
using MoSimLib;
using RobotFramework.Components;
using RobotFramework.Controllers.PidSystems;
using RobotFramework.Enums;
using UnityEngine;

public class MustangRobotics : RebuiltRobotBase
{
    [Header("Rollers")]
    [SerializeField] private RollerGroup intakeRollers;
    [SerializeField] private RollerGroup intakeReverseRollers;
    [SerializeField] private RollerGroup indexerRollers;
    [SerializeField] private RollerGroup launcherRollers;
    [SerializeField] private RollerGroup launcherReverseRollers;

    [Header("Interpolations")]
    [SerializeField] private RebuiltInterpolation flywheelInterpolation;

    [Header("Joints")]
    [SerializeField] private GenericJoint intakeJoint;

    [Header("PIDs")]
    [SerializeField] private PidConstants intakePidConstants;

    [Header("Mechanism Values")]
    [SerializeField] private float intakeStowedAngle = -120f;
    [SerializeField] private float intakeDeployedAngle = 0f;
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
    [SerializeField] private float aimTolerance = 4f;
    [SerializeField] private float aimHoldTolerance = 8f;

    [Header("Lights")]
    [SerializeField] private LEDStripController ledController;
    [SerializeField] private Light statusLight; // Optional Point Light for floor/chassis glow

    [Header("Drive")]
    [SerializeField, Range(0f, 1f)] private float driveTurnMultiplier = 0.6f;

    private bool _isFeeding;
    private float _targetIntakeAngle;
    private bool _intakeDeployed;
    private bool _intakeStowed;

    private Rigidbody _rb;
    private RebuiltAutoAimController _aim;

    protected override void Init()
    {
        _aim = GetComponent<RebuiltAutoAimController>();
        _rb = GetComponent<Rigidbody>();

        // Fallback flywheel RPM curve if no map is configured in the Inspector.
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
                new() { distance = 3.930f, value = 3200f },
                new() { distance = 4.056f, value = 3350f },
                new() { distance = 4.380f, value = 3500f },
                new() { distance = 4.710f, value = 3700f },
                new() { distance = 4.980f, value = 4100f },
                new() { distance = 5.130f, value = 4300f },
            });
        }

        flywheelInterpolation.Initialize(this);

        if (tofInterpolation != null && tofInterpolation.interpolationMap != null && tofInterpolation.interpolationMap.Length > 0)
        {
            tofInterpolation.Initialize(this);
        }

        Scheduler.AddSubsystems(Intake, HandleAutoAim, Shooter, Hopper);
        Scheduler.AddProtectedSystem(UpdateJoints, UpdateDriveSpeed, UpdateLights);
        Scheduler.AddLateRecursive(UpdatePids);

        intakeJoint.SetPid(intakePidConstants);
        _targetIntakeAngle = intakeStowedAngle;
        _intakeDeployed = false;
        _intakeStowed = false;

        if (ledController == null)
        {
            ledController = GetComponent<LEDStripController>();
        }
    }

    private void UpdatePids()
    {
        intakeJoint.UpdatePid(intakePidConstants);
    }

    private void Intake()
    {
        // Auto-deploy intake once at match start.
        if (!_intakeDeployed)
        {
            _intakeDeployed = true;
            _targetIntakeAngle = intakeDeployedAngle;
        }

        // Stow toggle (V / Gamepad North); pressing Intake deploys again.
        if (RobotSpecial)
        {
            _intakeStowed = true;
        }
        else if (IntakeAction)
        {
            _intakeStowed = false;
        }

        if (_intakeStowed)
        {
            _targetIntakeAngle = intakeStowedAngle;
            intakeRollers.Stop();
            intakeReverseRollers.Stop();
        }
        else if (IntakeAction)
        {
            _targetIntakeAngle = intakeDeployedAngle;
            intakeRollers.SetRpm(intakeRpm);
            intakeReverseRollers.SetRpm(-intakeRpm);
        }
        else if (WantsToShoot())
        {
            // Run intake rollers slowly and ramp the pivot up to help feed game pieces.
            intakeRollers.SetRpm(intakeRpm * 0.5f);
            intakeReverseRollers.SetRpm(-intakeRpm * 0.5f);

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
            return;
        }

        bool isPass = IsPassShot();
        bool farEnough = isPass || flywheelInterpolation.Distance > minHubShotDistance;
        float aimErr = _aim == null ? 0f : Mathf.Abs(_aim.GetRotationError());
        bool atSpeed = launcherRollers.AtSpeed();

        // Use tighter tolerance to start feeding and wider hold tolerance to avoid chatter.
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

        if (!_isFeeding)
        {
            indexerRollers.Stop();
        }
    }

    private void HandleAutoAim()
    {
        if (_aim == null || (!OuttakeAction && !AutoPass)) return;

        Vector3 virtualTarget = GetCompensatedTarget(out _);
        _aim.SetCustomTarget(virtualTarget);

        float dx = virtualTarget.x - transform.position.x;
        float dz = virtualTarget.z - transform.position.z;
        float distSq = dx * dx + dz * dz;

        float targetAngleDeg = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
        float ffDegPerSec = 0f;
        if (_rb != null && distSq > 0.25f)
        {
            Vector3 v = _rb.velocity;
            ffDegPerSec = Mathf.Clamp(((dx * v.z - dz * v.x) / distSq) * Mathf.Rad2Deg, -180f, 180f);
        }

        _aim.Aim(targetAngleDeg, ffDegPerSec);
    }

    private void Shooter()
    {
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

    private void UpdateJoints()
    {
        if (BaseGameManager.Instance == null || BaseGameManager.Instance.IsResetting || BaseGameManager.Instance.RobotState == RobotState.Disabled)
            return;

        if (intakeJoint == null || intakeJoint.GetRigidbody().Value == null) return;
        intakeJoint.SetTargetAngle(_targetIntakeAngle).withAxis(JointAxis.Z);
    }

    private void UpdateDriveSpeed()
    {
        if (DriveController == null) return;
        bool isEnabled = BaseGameManager.Instance != null && BaseGameManager.Instance.RobotState == RobotState.Enabled;
        bool slowForShot = isEnabled && WantsToShoot() && !ManualShoot;
        DriveController.SetDriveMp(slowForShot ? sotmSettings.shootingDriveMultiplier : 1f);
        DriveController.SetTurnMp(driveTurnMultiplier);
    }

    private bool WantsToShoot() => OuttakeAction || AutoPass || ManualShoot;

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

    // Two-pass velocity lead compensation for shooting on the move.
    private Vector3 GetCompensatedTarget(out bool isPass)
    {
        Vector3 baseTarget = GetBaseTarget(out isPass);
        if (_rb == null) return baseTarget;

        Vector3 origin = flywheelInterpolation.transformOverride == null
            ? transform.position
            : flywheelInterpolation.transformOverride.position;

        Vector3 fieldVel = _rb.velocity;
        fieldVel.y = 0f;

        Vector3 toBase = baseTarget - origin;
        toBase.y = 0f;
        float maxLead = Mathf.Max(0.5f, toBase.magnitude * 0.75f);

        Vector3 virtualTarget = baseTarget;
        for (int i = 0; i < 2; i++)
        {
            float dist = Vector3.Distance(origin, virtualTarget);
            Vector3 lead = fieldVel * GetTimeOfFlight(dist);
            if (lead.sqrMagnitude > maxLead * maxLead)
            {
                lead = lead.normalized * maxLead;
            }
            virtualTarget = baseTarget - lead;
        }

        return virtualTarget;
    }

    // LEDs show Blue in the neutral zone, Green in valid hub shot range, and Red when too close.
    private void UpdateLights()
    {
        if (BaseGameManager.Instance == null || BaseGameManager.Instance.IsResetting)
            return;

        Color targetColor;
        if (InNeutralZone())
        {
            targetColor = Color.blue;
        }
        else if (GetHubDistance() > minHubShotDistance)
        {
            targetColor = Color.green;
        }
        else
        {
            targetColor = Color.red;
        }

        if (ledController != null)
        {
            ledController.SetAllStrips(targetColor);
        }

        if (statusLight != null)
        {
            statusLight.color = targetColor;
        }
    }

    private float GetHubDistance()
    {
        if (flywheelInterpolation == null) return float.MaxValue;

        // Temporarily query the hub target without disturbing the active compensated target.
        Vector3 prevTarget = flywheelInterpolation.GetCurrentTarget();
        flywheelInterpolation.SetDefaultMap(DefaultMap.Hub);
        Vector3 hubPos = flywheelInterpolation.GetCurrentTarget();
        flywheelInterpolation.SetCustomTarget(prevTarget);

        Vector3 origin = flywheelInterpolation.transformOverride == null
            ? transform.position
            : flywheelInterpolation.transformOverride.position;

        return Vector3.Distance(origin, hubPos);
    }
}