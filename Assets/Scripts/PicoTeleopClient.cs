using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.XR;

public sealed class PicoTeleopClient : MonoBehaviour
{
    [Header("NERO gateway")]
    [SerializeField] string host = "192.168.3.7";
    [SerializeField] int port = 8768;
    [SerializeField] string pairingCode = "1111";
    [SerializeField] float sendHz = 60f;

    [Header("Right controller")]
    [SerializeField] bool useGripButton = true;

    ClientWebSocket socket;
    CancellationTokenSource cancellation;
    InputDevice rightController;
    readonly ConcurrentQueue<string> incoming = new ConcurrentQueue<string>();
    readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);
    readonly StringBuilder receiveMessage = new StringBuilder();
    string status = "starting";
    string sessionId;
    int sequence;
    int anchorId = -1;
    bool clutch;
    bool clutchRequestPending;
    Vector3 anchorPosition;
    Quaternion anchorRotation = Quaternion.identity;
    float nextPoseTime;
    float nextHeartbeatTime;
    bool lastGrip;

    [Serializable] class PairMessage { public string type = "pair"; public string code; }
    [Serializable] class BasicMessage { public string type; public int sequence; public int anchor_id; }
    [Serializable] class PairReply { public bool ok; public string type; public string session_id; public string error; }

    void Start()
    {
        Application.runInBackground = true;
        cancellation = new CancellationTokenSource();
        status = "connecting";
        _ = ConnectAndReceive(cancellation.Token);
    }

    async Task ConnectAndReceive(CancellationToken token)
    {
        try
        {
            socket = new ClientWebSocket();
            await socket.ConnectAsync(new Uri($"ws://{host}:{port}"), token);
            status = "pairing";
            await SendJson(JsonUtility.ToJson(new PairMessage { code = pairingCode }), token);
            var buffer = new byte[8192];
            while (socket.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                if (result.MessageType == WebSocketMessageType.Close) break;
                receiveMessage.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                if (result.EndOfMessage)
                {
                    incoming.Enqueue(receiveMessage.ToString());
                    receiveMessage.Clear();
                }
            }
            status = "disconnected";
        }
        catch (Exception error)
        {
            status = "error: " + error.Message;
        }
    }

    async Task SendJson(string json, CancellationToken token)
    {
        if (socket == null || socket.State != WebSocketState.Open) return;
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        await sendLock.WaitAsync(token);
        try
        {
            await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token);
        }
        finally { sendLock.Release(); }
    }

    void Update()
    {
        while (incoming.TryDequeue(out string message)) HandleReply(message);
        RefreshController();
        float now = Time.unscaledTime;
        if (clutch && anchorId >= 0 && now >= nextPoseTime)
        {
            nextPoseTime = now + 1f / Mathf.Clamp(sendHz, 10f, 90f);
            SendPose();
        }
        else if (!clutch && now >= nextHeartbeatTime)
        {
            nextHeartbeatTime = now + 0.1f;
            SendHeartbeat();
        }
    }

    void RefreshController()
    {
        if (!rightController.isValid)
            rightController = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (!rightController.isValid) return;

        bool grip = false;
        bool gripValid = useGripButton && rightController.TryGetFeatureValue(CommonUsages.gripButton, out grip);
        if (!gripValid)
            gripValid = rightController.TryGetFeatureValue(CommonUsages.triggerButton, out grip);

        if (gripValid && grip != lastGrip)
        {
            lastGrip = grip;
            if (grip) BeginClutch(); else ReleaseClutch();
        }
    }

    void BeginClutch()
    {
        if (clutch || clutchRequestPending || sessionId == null) return;
        if (!ReadPose(out Vector3 position, out Quaternion rotation)) return;
        anchorPosition = position;
        anchorRotation = rotation;
        clutchRequestPending = true;
        int next = ++sequence;
        _ = SendJson($"{{\"type\":\"clutch_begin\",\"sequence\":{next}}}", cancellation.Token);
    }

    void ReleaseClutch()
    {
        if (!clutch && !clutchRequestPending) return;
        clutch = false;
        clutchRequestPending = false;
        int next = ++sequence;
        _ = SendJson($"{{\"type\":\"clutch_release\",\"sequence\":{next},\"anchor_id\":{anchorId}}}", cancellation.Token);
        anchorId = -1;
    }

    void SendPose()
    {
        if (!ReadPose(out Vector3 position, out Quaternion rotation))
        {
            int next = ++sequence;
            _ = SendJson($"{{\"type\":\"pose\",\"sequence\":{next},\"anchor_id\":{anchorId},\"tracking_valid\":false,\"relative_position_m\":[0,0,0],\"relative_orientation_xyzw\":[0,0,0,1]}}", cancellation.Token);
            return;
        }
        Vector3 relative = position - anchorPosition;
        Quaternion relativeRotation = Quaternion.Inverse(anchorRotation) * rotation;
        int nextSequence = ++sequence;
        string json = string.Format(CultureInfo.InvariantCulture,
            "{{\"type\":\"pose\",\"sequence\":{0},\"anchor_id\":{1},\"tracking_valid\":true,\"relative_position_m\":[{2},{3},{4}],\"relative_orientation_xyzw\":[{5},{6},{7},{8}]}}",
            nextSequence, anchorId, relative.x, relative.y, relative.z,
            relativeRotation.x, relativeRotation.y, relativeRotation.z, relativeRotation.w);
        _ = SendJson(json, cancellation.Token);
    }

    void SendHeartbeat()
    {
        if (sessionId == null) return;
        int next = ++sequence;
        _ = SendJson($"{{\"type\":\"heartbeat\",\"sequence\":{next}}}", cancellation.Token);
    }

    bool ReadPose(out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        if (!rightController.isValid) return false;
        return rightController.TryGetFeatureValue(CommonUsages.devicePosition, out position)
            && rightController.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation);
    }

    void HandleReply(string json)
    {
        try
        {
            var pair = JsonUtility.FromJson<PairReply>(json);
            if (pair.type == "paired" && pair.ok)
            {
                sessionId = pair.session_id;
                status = "paired";
                return;
            }
            if (!pair.ok)
            {
                clutch = false;
                clutchRequestPending = false;
                anchorId = -1;
                status = string.IsNullOrEmpty(pair.error) ? "server rejected message" : pair.error;
                return;
            }
            var ack = JsonUtility.FromJson<BasicMessage>(json);
            if (ack.type == "ack" && clutchRequestPending)
            {
                anchorId = ack.anchor_id;
                clutchRequestPending = false;
                clutch = anchorId >= 0;
                status = clutch ? "clutch active" : "anchor rejected";
            }
        }
        catch (Exception error) { status = "invalid reply: " + error.Message; }
    }

    void OnGUI()
    {
        GUI.Label(new Rect(24, 24, 900, 32), $"NERO PICO Teleop | {status} | ws://{host}:{port}");
        GUI.Label(new Rect(24, 58, 900, 32), $"Session: {sessionId ?? "--"} | Anchor: {anchorId} | Grip: {clutch}");
        GUI.Label(new Rect(24, 92, 900, 32), "Start the PICO session on the PC; fixed pairing code: 1111; hold Grip to clutch.");
    }

    async void OnDestroy()
    {
        cancellation?.Cancel();
        if (socket != null && socket.State == WebSocketState.Open)
        {
            try { await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "application closed", CancellationToken.None); }
            catch { }
        }
        sendLock.Dispose();
        cancellation?.Dispose();
    }
}
