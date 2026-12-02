using UnityEngine;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// PROJECT ARCHITECTURE: Presentation / UI Layer
/// ROLE: Qu?n lý thông tin v? vòng ??u và ??ng h? ??m ng??c trên giao di?n.
/// RESPONSIBILITIES:
/// - Hi?n th? s? vòng ??u hi?n t?i (Ví d?: ROUND 3).
/// - Qu?n lý và hi?n th? ??ng h? ??m ng??c th?i gian tr? l?i c?a vòng ??u (time_limit) d?a trên s? ki?n question_start t? Server.
/// AI NOTE: Nh?n giá tr? th?i gian t? GameManager và t? ??m ng??c (Countdown timer) m?i frame.
/// </summary>
public class RoundManager : MonoBehaviour
{
    [Header("Round UI References")]
    public Text roundNumberText;
    public Text timerText;
    public Text multiplierText;
    public Text finalTotalsText;
    public BattleUiTextEffects textEffects;

    // Countdown timer state
    private System.DateTime _turnClosesAtUtc;
    private bool _timerRunning = false;
    [System.NonSerialized] public DuelHud duel;

    void Update()
    {
        if (!_timerRunning) return;
        var now = System.DateTime.UtcNow;
        var remaining = _turnClosesAtUtc - now;
        if (remaining.TotalSeconds <= 0)
        {
            timerText.text = "00:00";
            _timerRunning = false;
            return;
        }

        timerText.text = FormatTimeSpan(remaining);
    }

    string FormatTimeSpan(System.TimeSpan ts)
    {
        if (ts.TotalHours >= 1)
            return string.Format("{0:D2}:{1:D2}:{2:D2}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
        return string.Format("{0:D2}:{1:D2}", ts.Minutes, ts.Seconds);
    }

    // Show basic round/turn information (question is optional)
    public void ShowQuestion(string question)
    {
        if (timerText != null)
        {
            timerText.text = question ?? string.Empty;
        }
    }

    // Start a turn timer using ISO-8601 UTC opens/closes strings from server
    public void StartTurnTimer(int turnNumber, string opensAtIsoUtc, string closesAtIsoUtc)
    {
        duel?.Deadline(turnNumber, 0);
        if (roundNumberText != null)
        {
            roundNumberText.text = $"Turn {turnNumber}";
            textEffects?.Pop(roundNumberText);
        }

        if (string.IsNullOrEmpty(closesAtIsoUtc))
        {
            _timerRunning = false;
            return;
        }

        if (System.DateTime.TryParse(closesAtIsoUtc, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var closes))
        {
            _turnClosesAtUtc = closes.ToUniversalTime();
            duel?.Deadline(turnNumber, new System.DateTimeOffset(_turnClosesAtUtc).ToUnixTimeMilliseconds());
            _timerRunning = true;
        }
        else
        {
            Debug.LogWarning($"RoundManager: invalid closesAtIsoUtc='{closesAtIsoUtc}'");
            _timerRunning = false;
        }
    }

    public void StopTimer()
    {
        duel?.StopClock();
        _timerRunning = false;
    }

    public void ShowMultiplier(float multiplier)
    {
        if (multiplierText == null) return;
        multiplierText.text = multiplier.ToString("0.##") + "x";
        textEffects?.Pop(multiplierText);
    }

    public void ShowFinalTotals(System.Collections.Generic.Dictionary<string, long> totals)
    {
        if (finalTotalsText == null) return;
        if (totals == null || totals.Count == 0)
        {
            finalTotalsText.text = string.Empty;
            return;
        }
        // If totals contain keys like "turn_7_C", extract turn number and display as "Turn 7"
        try
        {
            foreach (var key in totals.Keys)
            {
                if (string.IsNullOrEmpty(key)) continue;
                var lower = key.ToLowerInvariant();
                if (lower.StartsWith("turn_"))
                {
                    var parts = key.Split('_');
                    if (parts.Length >= 2 && int.TryParse(parts[1], out int turnNum))
                    {
                        if (roundNumberText != null) roundNumberText.text = $"Turn {turnNum}";
                        break;
                    }
                }
            }
        }
        catch { }
        var sb = new System.Text.StringBuilder();
        foreach (var kv in totals)
        {
            sb.AppendLine($"{kv.Key}: {kv.Value}");
        }
        finalTotalsText.text = sb.ToString();
    }
}
