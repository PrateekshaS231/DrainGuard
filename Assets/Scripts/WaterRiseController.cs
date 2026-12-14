
using UnityEngine;
using System.Collections;

public class WaterRiseController : MonoBehaviour
{
    [Header("Operating Mode")]
    public bool physicalSensorMode = false;
    public DrainGuardMQTT mqtt;

    [Header("Downstream Water")]
    public Transform downstreamWater;
    public float riseSpeed = 20f;
    public float drainSpeed = 20f;
    public float startDelay = 0.5f;

    [Header("Physical Downstream Sensor Mapping")]
    public float downstreamNormalDistance = 10f;
    public float downstreamCriticalDistance = 4f;

    [Header("Physical Upstream Sensor Mapping")]
    public float upstreamNormalDistance = 15f;
    public float upstreamWarningDistance = 10f;
    public float upstreamCriticalDistance = 5f;

    [Header("Yellow Triggers")]
    public Collider[] yellowTriggers = new Collider[2];

    [Header("Red Triggers")]
    public Collider[] redTriggers = new Collider[2];

    [Header("Indicator Spheres")]
    public Renderer greenSphere;
    public Renderer yellowSphere;
    public Renderer redSphere;

    [Header("Upstream Water")]
    public Transform upstreamWater;
    public Transform waterToThin;
    public Transform waterFlow;

    [Range(0.1f, 1f)]
    public float thinXMultiplier = 0.9f;

    public float wipeDuration = 3f;

    [Header("Flood Gate")]
    public Transform gate;
    public float waitAtRed = 2f;
    public float gateLiftDistance = 0.5f;
    public float gateLiftSpeed = 0.5f;
    public float flowDelayAfterGate = 1f;

    private float initialWaterY;
    private Vector3 initialGatePosition;
    private Vector3 initialThinScale;
    private Vector3 initialFlowScale;
    private Vector3 initialUpstreamPosition;

    private Coroutine riseRoutine;
    private Coroutine physicalFlowRoutine;

    private bool yellowActivated;
    private bool gateIsOpen;
    private string lastLedCommand = "";

    private enum WaterLevel
    {
        Normal,
        Warning,
        Critical
    }

    private WaterLevel currentLevel = WaterLevel.Normal;

    void Awake()
    {
        if (downstreamWater != null)
            initialWaterY = downstreamWater.position.y;

        if (gate != null)
            initialGatePosition = gate.position;

        if (upstreamWater != null)
            initialUpstreamPosition = upstreamWater.position;

        if (waterToThin != null)
            initialThinScale = waterToThin.localScale;

        if (waterFlow != null)
        {
            initialFlowScale = waterFlow.localScale;
            waterFlow.gameObject.SetActive(false);
        }
    }

    void Start()
    {
        if (mqtt != null)
        {
            mqtt.OnUpstreamDistance += HandleUpstreamDistance;
            mqtt.OnDownstreamDistance += HandleDownstreamDistance;
            mqtt.OnWaterStatus += HandlePhysicalStatus;
            mqtt.OnGateStatus += HandlePhysicalGate;
        }

        ResetWater();
    }

    void OnDestroy()
    {
        if (mqtt != null)
        {
            mqtt.OnUpstreamDistance -= HandleUpstreamDistance;
            mqtt.OnDownstreamDistance -= HandleDownstreamDistance;
            mqtt.OnWaterStatus -= HandlePhysicalStatus;
            mqtt.OnGateStatus -= HandlePhysicalGate;
        }
    }

    // --------------------------------------------------
    // MANUAL SIMULATION
    // --------------------------------------------------

    public void StartWaterRise()
    {
        if (physicalSensorMode)
        {
            Debug.Log("Physical Sensor Mode is active.");
            return;
        }

        if (downstreamWater == null || gate == null)
        {
            Debug.LogError("Downstream water or Gate is not assigned!");
            return;
        }

        if (riseRoutine != null)
            StopCoroutine(riseRoutine);

        riseRoutine = StartCoroutine(RiseWater());
    }

    IEnumerator RiseWater()
    {
        yield return new WaitForSeconds(startDelay);

        float redHeight = GetTriggerHeight(redTriggers);

        if (float.IsInfinity(redHeight))
        {
            Debug.LogError("Red triggers are not assigned!");
            riseRoutine = null;
            yield break;
        }

        while (downstreamWater.position.y < redHeight)
        {
            MoveWater(riseSpeed);
            CheckWaterLevel();
            yield return null;
        }

        CheckWaterLevel();

        yield return new WaitForSeconds(waitAtRed);

        OpenVirtualGate(true);

        Vector3 openPosition =
            initialGatePosition + Vector3.up * gateLiftDistance;

        while (Vector3.Distance(gate.position, openPosition) > 0.001f)
        {
            gate.position = Vector3.MoveTowards(
                gate.position,
                openPosition,
                gateLiftSpeed * Time.deltaTime
            );

            yield return null;
        }

        gate.position = openPosition;

        yield return new WaitForSeconds(flowDelayAfterGate);

        yield return StartCoroutine(RevealWaterFlow());

        while (downstreamWater.position.y > initialWaterY)
        {
            MoveWater(-drainSpeed);
            CheckWaterLevel();
            yield return null;
        }

        Vector3 finalPosition = downstreamWater.position;
        finalPosition.y = initialWaterY;
        downstreamWater.position = finalPosition;

        CheckWaterLevel();

        CloseVirtualGate();

        riseRoutine = null;
    }

    IEnumerator RevealWaterFlow()
    {
        if (waterFlow == null)
            yield break;

        waterFlow.gameObject.SetActive(true);

        Vector3 hiddenScale = initialFlowScale;
        hiddenScale.y = 0f;

        waterFlow.localScale = hiddenScale;

        float elapsed = 0f;

        while (elapsed < wipeDuration)
        {
            elapsed += Time.deltaTime;

            float progress = Mathf.Clamp01(elapsed / wipeDuration);

            waterFlow.localScale = Vector3.Lerp(
                hiddenScale,
                initialFlowScale,
                progress
            );

            yield return null;
        }

        waterFlow.localScale = initialFlowScale;
    }

    void MoveWater(float speed)
    {
        Vector3 position = downstreamWater.position;

        position.y += speed * Time.deltaTime;

        if (speed > 0)
            position.y = Mathf.Min(
                position.y,
                GetTriggerHeight(redTriggers)
            );
        else
            position.y = Mathf.Max(position.y, initialWaterY);

        downstreamWater.position = position;
    }

    // --------------------------------------------------
    // PHYSICAL SENSOR INPUT
    // --------------------------------------------------

    void HandleUpstreamDistance(float distance)
    {
        if (!physicalSensorMode)
            return;

        if (distance <= upstreamCriticalDistance)
        {
            ActivateUpstreamWarning(true);
            SetIndicator(Color.red, false);
        }
        else if (distance <= upstreamWarningDistance)
        {
            ActivateUpstreamWarning(false);
            SetIndicator(Color.yellow, false);
        }
        else
        {
            ActivateUpstreamWarning(false);
        }
    }

    void HandleDownstreamDistance(float distance)
    {
        if (!physicalSensorMode || downstreamWater == null)
            return;

        float normalDistance = Mathf.Max(
            downstreamNormalDistance,
            downstreamCriticalDistance + 0.1f
        );

        float normalized = Mathf.InverseLerp(
            normalDistance,
            downstreamCriticalDistance,
            distance
        );

        float yellowHeight = GetTriggerHeight(yellowTriggers);
        float redHeight = GetTriggerHeight(redTriggers);

        float targetY;

        if (normalized <= 0f)
            targetY = initialWaterY;
        else if (normalized < 0.5f)
            targetY = Mathf.Lerp(
                initialWaterY,
                yellowHeight,
                normalized * 2f
            );
        else
            targetY = Mathf.Lerp(
                yellowHeight,
                redHeight,
                (normalized - 0.5f) * 2f
            );

        Vector3 position = downstreamWater.position;
        position.y = targetY;
        downstreamWater.position = position;
    }

    void HandlePhysicalStatus(string status)
    {
        if (!physicalSensorMode)
            return;

        status = status.ToUpperInvariant();

        if (status.Contains("CRITICAL"))
        {
            SetIndicator(Color.red, false);
            ActivateUpstreamWarning(true);
        }
        else if (status.Contains("WARNING"))
        {
            SetIndicator(Color.yellow, false);
            ActivateUpstreamWarning(false);
        }
        else
        {
            SetIndicator(Color.green, false);
            ActivateUpstreamWarning(false);
        }
    }

    void HandlePhysicalGate(string status)
    {
        if (!physicalSensorMode || gate == null)
            return;

        status = status.ToUpperInvariant();

        if (status.Contains("OPEN"))
        {
            if (status.Contains("OPENING") || status == "OPEN")
            {
                gateIsOpen = true;

                Vector3 openPosition =
                    initialGatePosition +
                    Vector3.up * gateLiftDistance;

                gate.position = openPosition;

                if (physicalFlowRoutine != null)
                    StopCoroutine(physicalFlowRoutine);

                physicalFlowRoutine = StartCoroutine(
                    RevealWaterFlow()
                );
            }
        }
        else if (status.Contains("CLOSED"))
        {
            CloseVirtualGate();
        }
    }

    void ActivateUpstreamWarning(bool critical)
    {
        if (waterToThin != null)
        {
            if (critical)
            {
                Vector3 scale = initialThinScale;
                scale.x *= thinXMultiplier;
                waterToThin.localScale = scale;
                yellowActivated = true;
            }
            else
            {
                waterToThin.localScale = initialThinScale;
                yellowActivated = false;
            }
        }
    }

    // --------------------------------------------------
    // INDICATORS AND PHYSICAL COMMANDS
    // --------------------------------------------------

    void SetIndicator(Color activeColor, bool sendCommand)
    {
        if (greenSphere != null)
            greenSphere.material.color =
                activeColor == Color.green ? Color.green : Color.gray;

        if (yellowSphere != null)
            yellowSphere.material.color =
                activeColor == Color.yellow ? Color.yellow : Color.gray;

        if (redSphere != null)
            redSphere.material.color =
                activeColor == Color.red ? Color.red : Color.gray;

        if (!sendCommand || mqtt == null)
            return;

        string command =
            activeColor == Color.red ? "RED" :
            activeColor == Color.yellow ? "YELLOW" : "GREEN";

        if (command != lastLedCommand)
        {
            mqtt.PublishLedCommand(command);
            lastLedCommand = command;
        }
    }

    void OpenVirtualGate(bool sendCommand)
    {
        if (gate == null)
            return;

        gateIsOpen = true;

        if (sendCommand && mqtt != null)
            mqtt.PublishGateCommand(true);
    }

    public void CloseVirtualGate()
    {
        gateIsOpen = false;

        if (gate != null)
            gate.position = initialGatePosition;

        // Stop any ongoing water-flow reveal animation
        if (physicalFlowRoutine != null)
        {
            StopCoroutine(physicalFlowRoutine);
            physicalFlowRoutine = null;
        }

        // Hide water flow whenever gate closes
        if (waterFlow != null)
        {
            waterFlow.localScale = initialFlowScale;
            waterFlow.gameObject.SetActive(false);
        }

        if (mqtt != null)
            mqtt.PublishGateCommand(false);

        Debug.Log("DrainGuard: Gate CLOSED. Water flow hidden.");
    }

    // --------------------------------------------------
    // EXISTING TRIGGER SYSTEM
    // --------------------------------------------------

    float GetTriggerHeight(Collider[] triggers)
    {
        float height = float.PositiveInfinity;

        foreach (Collider trigger in triggers)
        {
            if (trigger != null)
                height = Mathf.Min(height, trigger.bounds.min.y);
        }

        return height;
    }

    void CheckWaterLevel()
    {
        float waterHeight = downstreamWater.position.y;
        float yellowHeight = GetTriggerHeight(yellowTriggers);
        float redHeight = GetTriggerHeight(redTriggers);

        if (waterHeight >= redHeight)
        {
            currentLevel = WaterLevel.Critical;
            SetIndicator(Color.red, true);
        }
        else if (waterHeight >= yellowHeight)
        {
            currentLevel = WaterLevel.Warning;
            SetIndicator(Color.yellow, true);

            if (!yellowActivated && waterToThin != null)
            {
                Vector3 scale = initialThinScale;
                scale.x *= thinXMultiplier;
                waterToThin.localScale = scale;

                yellowActivated = true;
            }
        }
        else
        {
            currentLevel = WaterLevel.Normal;
            SetIndicator(Color.green, true);

            if (yellowActivated && waterToThin != null)
            {
                waterToThin.localScale = initialThinScale;
                yellowActivated = false;
            }
        }
    }

    // --------------------------------------------------
    // RESET
    // --------------------------------------------------

    public void ResetWater()
    {
        if (riseRoutine != null)
        {
            StopCoroutine(riseRoutine);
            riseRoutine = null;
        }

        if (physicalFlowRoutine != null)
        {
            StopCoroutine(physicalFlowRoutine);
            physicalFlowRoutine = null;
        }

        if (downstreamWater != null)
        {
            Vector3 position = downstreamWater.position;
            position.y = initialWaterY;
            downstreamWater.position = position;
        }

        if (gate != null)
            gate.position = initialGatePosition;

        gateIsOpen = false;

        if (upstreamWater != null)
            upstreamWater.position = initialUpstreamPosition;

        if (waterToThin != null)
        {
            waterToThin.localScale = initialThinScale;
            waterToThin.gameObject.SetActive(true);
        }

        if (waterFlow != null)
        {
            waterFlow.localScale = initialFlowScale;
            waterFlow.gameObject.SetActive(false);
        }

        yellowActivated = false;
        lastLedCommand = "";

        SetIndicator(Color.green, !physicalSensorMode);
    }
}
