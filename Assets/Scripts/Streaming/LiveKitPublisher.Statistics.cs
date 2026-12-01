using System;
using System.Collections.Generic;
using LiveKit;
using LiveKit.Proto;
using UnityEngine;

public sealed partial class LiveKitPublisher
{
    private GetSessionStatsInstruction _pendingStatistics;
    private double _statisticsRequestedAt;
    private double _nextStatistics;
    private bool _statisticsWarned;
    private long _statisticsBatch;
    private readonly HashSet<string> _encodingRids = new HashSet<string>();
    private readonly Dictionary<string, PreviousVideoStatistics> _previousStatistics =
        new Dictionary<string, PreviousVideoStatistics>();
    private readonly Dictionary<string, string> _codecStatistics = new Dictionary<string, string>();
    private struct PreviousVideoStatistics
    {
        public uint Sent;
        public uint Encoded;
        public double EncodeSeconds;
        public double ReceivedAt;
        public bool HasSent;
        public bool HasEncoded;
        public bool HasEncodeTime;
        public bool HasBytes;
        public ulong Bytes;
        public ulong Packets;
        public double PacketSendDelay;
        public bool HasPackets;
        public bool HasPacketSendDelay;
    }

    private void UpdateWebRtcStatistics()
    {
        if (!_videoPublished || _videoTrack == null) return;
        double now = Time.realtimeSinceStartupAsDouble;
        MonitorNativeEncoderFailures(now);
        if (_pendingStatistics != null)
        {
            if (!_pendingStatistics.IsDone)
            {
                if (!_statisticsWarned && now - _statisticsRequestedAt > 10)
                {
                    _statisticsWarned = true;
                    Diagnostic("Stats.Pending", "Stats callback delayed; no overlapping requests are created.", false);
                }
                return;
            }
            var result = _pendingStatistics;
            _pendingStatistics = null;
            if (!result.IsError && result.Stats != null) ReportVideoStatistics(result.Stats, now);
            else Diagnostic("Stats.Unavailable", "SDK GetStats returned no usable result.", false);
            _nextStatistics = now + Math.Max(5, performanceLogInterval);
        }
        if (now < _nextStatistics) return;
        _statisticsRequestedAt = now;
        _statisticsWarned = false;
        _pendingStatistics = ((ITrack)_videoTrack).GetStats();
    }

    private void ReportVideoStatistics(RtcStats[] statistics, double now)
    {
        bool found = false;
        long batch = ++_statisticsBatch;
        int layers = 0;
        int encodingLayers = 0;
        bool high = false;
        bool medium = false;
        bool low = false;
        bool highHardware = false;
        bool mediumHardware = false;
        bool lowHardware = false;
        _encodingRids.Clear();
        _codecStatistics.Clear();
        foreach (var entry in statistics)
            if (entry.Codec?.Rtc != null && entry.Codec.Codec_?.HasMimeType == true)
                _codecStatistics[entry.Codec.Rtc.Id] = entry.Codec.Codec_.MimeType;
        foreach (var entry in statistics)
        {
            var rtp = entry.OutboundRtp;
            if (rtp?.Outbound == null || rtp.Stream?.Kind != "video") continue;
            found = true;
            string id = rtp.Rtc?.Id ?? "video";
            var outbound = rtp.Outbound;
            bool previous = _previousStatistics.TryGetValue(id, out var before);
            double seconds = Math.Max(.001, now - before.ReceivedAt);
            bool sentValid = previous && before.HasSent && outbound.HasFramesSent && outbound.FramesSent >= before.Sent;
            bool encodedValid = previous && before.HasEncoded && outbound.HasFramesEncoded &&
                outbound.FramesEncoded >= before.Encoded;
            uint sent = sentValid ? outbound.FramesSent - before.Sent : 0;
            uint encoded = encodedValid ? outbound.FramesEncoded - before.Encoded : 0;
            layers++;
            if (encodedValid && encoded > 0)
            {
                encodingLayers++;
                if (outbound.HasRid && !string.IsNullOrEmpty(outbound.Rid)) _encodingRids.Add(outbound.Rid);
                high |= outbound.FrameWidth == 1920 && outbound.FrameHeight == 1080;
                medium |= outbound.FrameWidth == 1280 && outbound.FrameHeight == 720;
                low |= outbound.FrameWidth == 854 && outbound.FrameHeight == 480;
            }
            string encoding = encodedValid && encoded > 0 && before.HasEncodeTime && outbound.HasTotalEncodeTime &&
                outbound.TotalEncodeTime >= before.EncodeSeconds
                ? Number((outbound.TotalEncodeTime - before.EncodeSeconds) * 1000 / encoded) : "n/a";
            string mime = null;
            if (rtp.Stream.HasCodecId) _codecStatistics.TryGetValue(rtp.Stream.CodecId, out mime);
            if (mime == null && _room?.LocalParticipant?.Tracks.TryGetValue(_videoTrack.Sid, out var publication) == true)
                mime = publication.MimeType;
            string implementation = outbound.HasEncoderImplementation ? outbound.EncoderImplementation : null;
            bool? efficient = outbound.HasPowerEfficientEncoder ? outbound.PowerEfficientEncoder : (bool?)null;
            bool hasEncoded = outbound.HasFramesEncoded && outbound.FramesEncoded > 0;
            string hardware = hasEncoded ? ClassifyEncoder(implementation, mime, efficient) : "unknown";
            bool activeHardware = encodedValid && sentValid && encoded > 0 && sent > 0 &&
                hardware == "true" && outbound.HasRid && !string.IsNullOrEmpty(outbound.Rid) &&
                (!outbound.HasActive || outbound.Active);
            highHardware |= activeHardware && outbound.FrameWidth == 1920 && outbound.FrameHeight == 1080;
            mediumHardware |= activeHardware && outbound.FrameWidth == 1280 && outbound.FrameHeight == 720;
            lowHardware |= activeHardware && outbound.FrameWidth == 854 && outbound.FrameHeight == 480;
            ulong bytes = rtp.Sent?.BytesSent ?? 0;
            bool hasBytes = rtp.Sent?.HasBytesSent == true;
            bool bytesValid = previous && before.HasBytes && hasBytes && bytes >= before.Bytes;
            ulong packets = rtp.Sent?.PacketsSent ?? 0;
            bool hasPackets = rtp.Sent?.HasPacketsSent == true;
            bool delayValid = previous && hasPackets && before.HasPackets &&
                packets > before.Packets && before.HasPacketSendDelay && outbound.HasTotalPacketSendDelay &&
                outbound.TotalPacketSendDelay >= before.PacketSendDelay;
            Debug.Log("[StreamingWebRTC] utc=" + DateTime.UtcNow.ToString("O") + " sid=" + _videoTrack.Sid +
                " statsBatch=" + batch + " windowSeconds=" + (previous ? Number(seconds) : "n/a") +
                " rid=" + (outbound.HasRid ? outbound.Rid : "unknown") +
                " streamFps=" + (sentValid ? Number(sent / seconds) : "n/a") +
                " encodeFps=" + (encodedValid ? Number(encoded / seconds) : "n/a") +
                " encodeMs=" + encoding + " encoderName=" + SanitizeDiagnostic(implementation ?? "unknown") +
                " codec=" + (mime ?? "unknown") + " hardwareEncoding=" + hardware +
                " sentKbps=" + (bytesValid ? Number((bytes - before.Bytes) * 8.0 / seconds / 1000) : "n/a") +
                " width=" + (outbound.HasFrameWidth ? outbound.FrameWidth.ToString() : "n/a") +
                " height=" + (outbound.HasFrameHeight ? outbound.FrameHeight.ToString() : "n/a") +
                " powerEfficient=" + (outbound.HasPowerEfficientEncoder ?
                    outbound.PowerEfficientEncoder.ToString() : "n/a") +
                " requestedMode=" + encoderMode + " selectedBackend=" + encoderBackend +
                " targetFps=" + framesPerSecond + " framesEncoded=" + outbound.FramesEncoded +
                " framesSent=" + outbound.FramesSent + " encodedInWindow=" + encoded +
                " sentInWindow=" + sent + " encodedDeltaValid=" + encodedValid.ToString().ToLowerInvariant() +
                " sentDeltaValid=" + sentValid.ToString().ToLowerInvariant() +
                " sourceEpoch=" + _captureSourceEpoch +
                " active=" + (outbound.HasActive ? outbound.Active.ToString() : "n/a") +
                " qualityLimitation=" + (outbound.HasQualityLimitationReason ?
                    outbound.QualityLimitationReason.ToString() : "n/a") +
                " targetKbps=" + (outbound.HasTargetBitrate ? Number(outbound.TargetBitrate / 1000) : "n/a") +
                " encoderDroppedFrames=n/a encoderQueueMs=n/a" +
                " packetSendDelayMs=" + (delayValid ? Number((outbound.TotalPacketSendDelay -
                    before.PacketSendDelay) * 1000 / (packets - before.Packets)) : "n/a") +
                " statsRequestMs=" + Number((now - _statisticsRequestedAt) * 1000) +
                NetworkEvidence(statistics, id) +
                " bytesSent=" + bytes);
            ValidateEncoderEvidence(implementation, mime, efficient, hasEncoded);
            _previousStatistics[id] = new PreviousVideoStatistics
            {
                Sent = outbound.FramesSent, Encoded = outbound.FramesEncoded,
                EncodeSeconds = outbound.TotalEncodeTime, ReceivedAt = now,
                HasSent = outbound.HasFramesSent, HasEncoded = outbound.HasFramesEncoded,
                HasEncodeTime = outbound.HasTotalEncodeTime, HasBytes = hasBytes, Bytes = bytes,
                Packets = packets, HasPackets = hasPackets, PacketSendDelay = outbound.TotalPacketSendDelay,
                HasPacketSendDelay = outbound.HasTotalPacketSendDelay
            };
        }
        if (found)
            Debug.Log("[StreamingLayers] utc=" + DateTime.UtcNow.ToString("O") + " statsBatch=" + batch +
                " observedOutboundLayers=" + layers + " encodingLayersInWindow=" + encodingLayers +
                " distinctEncodingRids=" + _encodingRids.Count +
                " high1080Active=" + high + " medium720Active=" + medium + " low480Active=" + low +
                " high1080Nvenc=" + highHardware + " medium720Nvenc=" + mediumHardware +
                " low480Nvenc=" + lowHardware + " allThreeNvencActive=" +
                (highHardware && mediumHardware && lowHardware && _encodingRids.Count >= 3) +
                " scope=sender_not_FE");
        if (!found)
            Diagnostic("Stats.Unavailable", "SDK provided no outbound video stats; published FPS is unknown.", false);
    }

    private static string NetworkEvidence(RtcStats[] statistics, string outboundId)
    {
        foreach (var entry in statistics)
        {
            var remote = entry.RemoteInboundRtp;
            var report = remote?.RemoteInbound;
            if (report?.HasLocalId != true || report.LocalId != outboundId) continue;
            return " packetsLost=" + (remote.Received?.HasPacketsLost == true ?
                remote.Received.PacketsLost.ToString() : "n/a") +
                " rttMs=" + (report.HasRoundTripTime ? Number(report.RoundTripTime * 1000) : "n/a") +
                " fractionLost=" + (report.HasFractionLost ? Number(report.FractionLost) : "n/a");
        }
        return " packetsLost=n/a rttMs=n/a fractionLost=n/a";
    }

    private void ResetWebRtcStatistics()
    {
        _pendingStatistics = null;
        _previousStatistics.Clear();
        _codecStatistics.Clear();
        _nextStatistics = Time.realtimeSinceStartupAsDouble;
    }
}
