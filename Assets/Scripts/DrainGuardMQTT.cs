
using UnityEngine;
using System;
using System.Text;
using System.Globalization;
using System.Threading.Tasks;
using System.Collections.Concurrent;
using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Protocol;

public class DrainGuardMQTT : MonoBehaviour
{
    [Header("EMQX Connection")]
    [SerializeField] private string brokerAddress = "l215bb1f.ala.asia-southeast1.emqxsl.com";
    [SerializeField] private int websocketPort = 8084;
    [SerializeField] private string username = "Prateeksha";
    [SerializeField] private string password = "IOTLabExp-9";

    private IMqttClient mqttClient;

    private class MQTTMessage
    {
        public string topic;
        public string payload;

        public MQTTMessage(string topic, string payload)
        {
            this.topic = topic;
            this.payload = payload;
        }
    }

    private ConcurrentQueue<MQTTMessage> receivedMessages =
        new ConcurrentQueue<MQTTMessage>();

    // Latest physical sensor readings
    public float UpstreamDistance { get; private set; }
    public float DownstreamDistance { get; private set; }

    public string WaterStatus { get; private set; } = "NORMAL";
    public string GateStatus { get; private set; } = "CLOSED";
    public string RainStatus { get; private set; } = "NOT DETECTED";

    // Events for other Unity scripts
    public event Action<float> OnUpstreamDistance;
    public event Action<float> OnDownstreamDistance;
    public event Action<string> OnWaterStatus;
    public event Action<string> OnGateStatus;
    public event Action<string> OnRainStatus;

    public bool IsConnected
    {
        get { return mqttClient != null && mqttClient.IsConnected; }
    }

    async void Start()
    {
        await ConnectToBroker();
    }

    async Task ConnectToBroker()
    {
        if (string.IsNullOrWhiteSpace(brokerAddress) ||
            string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password))
        {
            Debug.LogError(
                "Please enter your EMQX connection details in the Inspector."
            );
            return;
        }

        try
        {
            var factory = new MqttFactory();
            mqttClient = factory.CreateMqttClient();

            mqttClient.ConnectedAsync += e =>
            {
                receivedMessages.Enqueue(
                    new MQTTMessage("SYSTEM", "Connected to EMQX!")
                );

                return Task.CompletedTask;
            };

            mqttClient.DisconnectedAsync += e =>
            {
                receivedMessages.Enqueue(
                    new MQTTMessage("SYSTEM", "Disconnected from EMQX!")
                );

                return Task.CompletedTask;
            };

            mqttClient.ApplicationMessageReceivedAsync += e =>
            {
                var payload = e.ApplicationMessage.PayloadSegment;

                string message = Encoding.UTF8.GetString(
                    payload.Array,
                    payload.Offset,
                    payload.Count
                );

                receivedMessages.Enqueue(
                    new MQTTMessage(
                        e.ApplicationMessage.Topic,
                        message.Trim()
                    )
                );

                return Task.CompletedTask;
            };

            var options = new MqttClientOptionsBuilder()
                .WithClientId("DrainGuard-Unity-" +
                    Guid.NewGuid().ToString("N").Substring(0, 8))
                .WithCredentials(username, password)
                .WithWebSocketServer(o =>
                    o.WithUri($"wss://{brokerAddress}:{websocketPort}/mqtt"))
                .WithTlsOptions(o => o.UseTls())
                .Build();

            await mqttClient.ConnectAsync(options);

            await mqttClient.SubscribeAsync(
                new MqttTopicFilterBuilder()
                    .WithTopic("drainguard/#")
                    .WithQualityOfServiceLevel(
                        MqttQualityOfServiceLevel.AtMostOnce)
                    .Build()
            );

            Debug.Log("Subscribed to DrainGuard MQTT topics!");
        }
        catch (Exception ex)
        {
            Debug.LogError("EMQX connection failed: " + ex.Message);
        }
    }

    void Update()
    {
        while (receivedMessages.TryDequeue(out MQTTMessage message))
        {
            ProcessMessage(message.topic, message.payload);
        }
    }

    void ProcessMessage(string topic, string payload)
    {
        Debug.Log("[DrainGuard MQTT] " + topic + " : " + payload);

        switch (topic)
        {
            case "SYSTEM":
                return;

            case "drainguard/sensors/upstream":
                if (float.TryParse(
                    payload,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out float upstream))
                {
                    UpstreamDistance = upstream;
                    OnUpstreamDistance?.Invoke(upstream);
                }
                break;

            case "drainguard/sensors/downstream":
                if (float.TryParse(
                    payload,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out float downstream))
                {
                    DownstreamDistance = downstream;
                    OnDownstreamDistance?.Invoke(downstream);
                }
                break;

            case "drainguard/status":
                WaterStatus = payload.ToUpperInvariant();
                OnWaterStatus?.Invoke(WaterStatus);
                break;

            case "drainguard/gate":
                GateStatus = payload.ToUpperInvariant();
                OnGateStatus?.Invoke(GateStatus);
                break;

            case "drainguard/sensors/rain":
                RainStatus = payload.ToUpperInvariant();
                OnRainStatus?.Invoke(RainStatus);
                break;
        }
    }

    // Unity can request the physical gate to open
    public async void PublishGateCommand(bool open)
    {
        string command = open ? "OPEN" : "CLOSE";

        await PublishMessage(
            "drainguard/commands/gate",
            command
        );
    }

    // Unity can request a physical LED state
    public async void PublishLedCommand(string color)
    {
        await PublishMessage(
            "drainguard/commands/led",
            color.ToUpperInvariant()
        );
    }

    async Task PublishMessage(string topic, string payload)
    {
        if (!IsConnected)
        {
            Debug.LogWarning(
                "Cannot send command. MQTT is not connected."
            );
            return;
        }

        try
        {
            var message = new MqttApplicationMessageBuilder()
                .WithTopic(topic)
                .WithPayload(payload)
                .WithQualityOfServiceLevel(
                    MqttQualityOfServiceLevel.AtMostOnce
                )
                .Build();

            await mqttClient.PublishAsync(message);

            Debug.Log(
                "[DrainGuard MQTT] Sent " + topic + " : " + payload
            );
        }
        catch (Exception ex)
        {
            Debug.LogError("MQTT publish failed: " + ex.Message);
        }
    }

    async void OnDestroy()
    {
        if (mqttClient != null)
        {
            if (mqttClient.IsConnected)
                await mqttClient.DisconnectAsync();

            mqttClient.Dispose();
        }
    }
}
