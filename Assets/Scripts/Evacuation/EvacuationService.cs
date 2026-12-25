using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using HubTwin.Core;
using UnityEngine;

namespace HubTwin.Evacuation
{
    /// <summary>
    /// 突发大客流应急疏散确定性仿真服务。
    /// 独立维护疏散演示状态，不改写 SimulationRunner / MockDataSource 的常规运行态势快照。
    /// 坐标与区域元数据统一读取 HubLayout。
    /// </summary>
    public class EvacuationService
    {
        private readonly List<EvacuationScenario> _scenarios = new List<EvacuationScenario>();
        private SimulationRunner _sim;
        private EvacuationScenario _active;
        private readonly EvacuationState _state = new EvacuationState();

        private double _remainingExact;
        private double _simTimeMinutes;
        private float _notifyAccumulator;
        private const float NotifyIntervalSeconds = 0.10f;
        private const float ReplayIntervalMinutes = 0.15f;
        private float _lastReplayTime;
        private float _peakRatio;
        private string _peakZoneId = string.Empty;

        private readonly List<EvacuationReplayFrame> _replayFrames = new List<EvacuationReplayFrame>();
        private readonly Dictionary<string, EvacuationScenarioSummary> _summaries = new Dictionary<string, EvacuationScenarioSummary>();

        public IReadOnlyList<EvacuationScenario> Scenarios { get { return _scenarios; } }
        public EvacuationScenario ActiveScenario { get { return _active; } }
        public EvacuationState Current { get { return _state.Clone(); } }
        public string LoadError { get { return null == _loadError ? null : _loadError; } }
        private string _loadError;
        public bool IsLoaded { get { return string.IsNullOrEmpty(_loadError) && _scenarios.Count > 0; } }

        public bool IsReplaying { get; private set; }
        public float ReplayNormalized { get; private set; }
        public IReadOnlyList<EvacuationReplayFrame> ReplayFrames { get { return _replayFrames; } }
        public EvacuationPlanComparison LastComparison { get; private set; }

        public event Action<EvacuationState> StateChanged;

        public void Initialize(SimulationRunner sim)
        {
            _sim = sim;
            _scenarios.Clear();
            _loadError = null;

            string err;
            var loaded = EvacuationScenarioLoader.LoadFromResources(out err);
            if (loaded == null || !string.IsNullOrEmpty(err))
            {
                _loadError = string.IsNullOrEmpty(err) ? "未知情景加载错误" : err;
                ApplyErrorState();
                return;
            }

            for (int i = 0; i < loaded.Count; i++)
            {
                var s = loaded[i];
                if (HubLayout.GetZone(s.eventZoneId) == null)
                    Debug.LogWarning("[Evacuation] 事件区域不存在于 HubLayout：" + s.eventZoneId);
                for (int j = 0; j < s.exitZoneIds.Count; j++)
                {
                    if (HubLayout.GetZone(s.exitZoneIds[j]) == null)
                        Debug.LogWarning("[Evacuation] 出口区域不存在于 HubLayout：" + s.exitZoneIds[j]);
                }
                _scenarios.Add(s);
            }

            SelectScenario(_scenarios[0].id);
        }

        public void SelectScenario(string id)
        {
            if (!IsLoaded)
            {
                Debug.LogError("[Evacuation] 情景未加载，无法选择情景：" + LoadError);
                return;
            }

            EvacuationScenario found = null;
            for (int i = 0; i < _scenarios.Count; i++)
            {
                if (_scenarios[i].id == id)
                {
                    found = _scenarios[i];
                    break;
                }
            }

            if (found == null)
            {
                Debug.LogError("[Evacuation] 未找到指定情景 ID：" + id);
                return;
            }

            _active = found;
            ResetCounters(EvacuationRunState.Idle);
            Debug.Log(string.Format("[Evacuation] 已选择情景 {0}（{1}），初始人数={2}，通道容量={3:F0}/分，阈值={4:F2}",
                _active.id, _active.displayName, _active.initialPeople, _active.channelCapacityPerMin, _active.congestionThreshold));
            RaiseChanged();
        }

        public void Start()
        {
            if (!EnsureActive()) return;
            if (_state.state == EvacuationRunState.Running) return;

            if (_state.state == EvacuationRunState.Paused)
            {
                Resume();
                return;
            }

            ResetCounters(EvacuationRunState.Running);
            EvaluateBottleneck();
            RecordReplayFrame(true);
            Debug.Log(string.Format("[Evacuation] 开始推演：{0}，初始 {1} 人", _active.id, _active.initialPeople));
            RaiseChanged();
        }

        public void Pause()
        {
            if (!EnsureActive()) return;
            if (_state.state != EvacuationRunState.Running) return;
            _state.state = EvacuationRunState.Paused;
            Debug.Log(string.Format("[Evacuation] 暂停推演：{0}，已疏散 {1}/{2}（{3:P1}）",
                _active.id, _state.evacuatedPeople, _state.initialPeople, _state.progress));
            RaiseChanged();
        }

        public void Resume()
        {
            if (!EnsureActive()) return;
            if (_state.state != EvacuationRunState.Paused) return;
            _state.state = EvacuationRunState.Running;
            Debug.Log(string.Format("[Evacuation] 继续推演：{0}，剩余 {1} 人", _active.id, _state.remainingPeople));
            RaiseChanged();
        }

        public void Reset()
        {
            if (!EnsureActive()) return;
            ResetCounters(EvacuationRunState.Reset);
            Debug.Log(string.Format("[Evacuation] 重置推演：{0}，恢复初始 {1} 人", _active.id, _active.initialPeople));
            RaiseChanged();
        }

        /// <summary>由运行时驱动每帧调用，依据 SimClock 倍速与暂停状态推进确定性仿真。</summary>
        public void Tick(float realDeltaSeconds)
        {
            if (!IsLoaded || _active == null) return;
            if (_state.state != EvacuationRunState.Running) return;
            if (_sim != null && _sim.Clock != null && _sim.Clock.Paused) return;
            if (realDeltaSeconds <= 0f) return;

            float timeScale = (_sim != null && _sim.Clock != null) ? _sim.Clock.TimeScale : 60f;
            float simDeltaMinutes = realDeltaSeconds * timeScale / 60f;
            Step(simDeltaMinutes);

            _notifyAccumulator += realDeltaSeconds;
            if (_state.state == EvacuationRunState.Completed || _notifyAccumulator >= NotifyIntervalSeconds)
            {
                _notifyAccumulator = 0f;
                RaiseChanged();
            }
        }

        /// <summary>确定性单步推进（单位：模拟分钟），便于测试与外部精确驱动。</summary>
        public void Step(float simDeltaMinutes)
        {
            if (!IsLoaded || _active == null) return;
            if (_state.state != EvacuationRunState.Running) return;
            if (simDeltaMinutes <= 0f) return;

            double remainingDt = simDeltaMinutes;
            while (remainingDt > 1e-6 && _state.state == EvacuationRunState.Running)
            {
                double subDt = Math.Min(remainingDt, (double)ReplayIntervalMinutes);
                remainingDt -= subDt;

                double maxPass = _active.channelCapacityPerMin * subDt;
                if (maxPass >= _remainingExact - 1e-4)
                {
                    double actualDt = _active.channelCapacityPerMin > 0f
                        ? (_remainingExact / _active.channelCapacityPerMin)
                        : 0.0;
                    _simTimeMinutes += actualDt;
                    _state.simulationTime = (float)_simTimeMinutes;
                    _state.lastStepThroughput = (float)_remainingExact;
                    _remainingExact = 0.0;
                    _state.remainingPeople = 0;
                    _state.evacuatedPeople = _active.initialPeople;
                    _state.progress = 1f;
                    _state.bottleneckZoneId = string.Empty;
                    _state.bottleneckRatio = 0f;
                    _state.isCongested = false;
                    _state.state = EvacuationRunState.Completed;
                    RecordReplayFrame(true);
                    SaveCurrentSummary();
                    Debug.Log(string.Format("[Evacuation] 推演完成：{0}，耗时 {1:F2} 模拟分钟，共疏散 {2} 人",
                        _active.id, _state.simulationTime, _state.evacuatedPeople));
                    return;
                }

                _remainingExact = Math.Max(0.0, _remainingExact - maxPass);
                _simTimeMinutes += subDt;
                _state.simulationTime = (float)_simTimeMinutes;
                _state.lastStepThroughput = (float)maxPass;

                int remaining = Mathf.Clamp((int)Math.Ceiling(_remainingExact - 1e-6), 0, _active.initialPeople);
                _state.remainingPeople = remaining;
                _state.evacuatedPeople = _active.initialPeople - remaining;
                _state.progress = _active.initialPeople > 0
                    ? Mathf.Clamp01((float)(1.0 - _remainingExact / _active.initialPeople))
                    : 1f;
                EvaluateBottleneck();
                if (_state.simulationTime - _lastReplayTime >= ReplayIntervalMinutes - 1e-4f)
                    RecordReplayFrame(false);
            }
        }

        private void EvaluateBottleneck()
        {
            if (_active == null || _active.effectiveQueueCapacity <= 0f)
            {
                _state.bottleneckRatio = 0f;
                _state.bottleneckZoneId = string.Empty;
                _state.isCongested = false;
                return;
            }

            float ratio = (float)(_remainingExact / _active.effectiveQueueCapacity);
            bool congested = ratio >= _active.congestionThreshold;
            _state.bottleneckRatio = ratio;
            _state.isCongested = congested;
            _state.bottleneckZoneId = congested
                ? (!string.IsNullOrEmpty(_active.restrictedZoneId) ? _active.restrictedZoneId : _active.eventZoneId)
                : string.Empty;
            if (ratio > _peakRatio)
            {
                _peakRatio = ratio;
                _peakZoneId = !string.IsNullOrEmpty(_active.restrictedZoneId) ? _active.restrictedZoneId : _active.eventZoneId;
            }
        }

        private void ResetCounters(EvacuationRunState targetState)
        {
            IsReplaying = false;
            ReplayNormalized = 0f;
            _replayFrames.Clear();
            _lastReplayTime = -1f;
            _peakRatio = 0f;
            _peakZoneId = string.Empty;

            _notifyAccumulator = 0f;
            _simTimeMinutes = 0.0;
            _remainingExact = _active.initialPeople;

            _state.scenarioId = _active.id;
            _state.scenarioName = _active.displayName;
            _state.eventZoneId = _active.eventZoneId;
            _state.restrictedZoneId = _active.restrictedZoneId ?? string.Empty;
            _state.simulationTime = 0f;
            _state.initialPeople = _active.initialPeople;
            _state.evacuatedPeople = 0;
            _state.remainingPeople = _active.initialPeople;
            _state.progress = 0f;
            _state.state = targetState;
            _state.bottleneckZoneId = string.Empty;
            _state.bottleneckRatio = 0f;
            _state.congestionThreshold = _active.congestionThreshold;
            _state.isCongested = false;
            _state.channelCapacityPerMin = _active.channelCapacityPerMin;
            _state.effectiveQueueCapacity = _active.effectiveQueueCapacity;
            _state.lastStepThroughput = 0f;
        }

        private void ApplyErrorState()
        {
            _active = null;
            _remainingExact = 0.0;
            _simTimeMinutes = 0.0;
            _state.scenarioId = string.Empty;
            _state.scenarioName = "情景加载失败";
            _state.state = EvacuationRunState.Idle;
            _state.bottleneckZoneId = string.Empty;
            _state.bottleneckRatio = 0f;
            _state.isCongested = false;
            RaiseChanged();
        }

        private bool EnsureActive()
        {
            if (IsLoaded && _active != null) return true;
            Debug.LogError("[Evacuation] 情景不可用：" + (LoadError ?? "未选择有效情景"));
            return false;
        }

        private void RaiseChanged()
        {
            var handler = StateChanged;
            if (handler != null) handler(_state.Clone());
        }

        private void RecordReplayFrame(bool force)
        {
            if (!force && _state.simulationTime - _lastReplayTime < ReplayIntervalMinutes) return;
            _lastReplayTime = _state.simulationTime;
            _replayFrames.Add(new EvacuationReplayFrame
            {
                simulationTime = _state.simulationTime,
                evacuatedPeople = _state.evacuatedPeople,
                remainingPeople = _state.remainingPeople,
                progress = _state.progress,
                bottleneckZoneId = _state.bottleneckZoneId ?? string.Empty,
                bottleneckRatio = _state.bottleneckRatio,
                isCongested = _state.isCongested
            });
        }

        private void SaveCurrentSummary()
        {
            if (_active == null) return;
            _summaries[_active.id] = new EvacuationScenarioSummary
            {
                scenarioId = _active.id,
                planLabel = string.IsNullOrEmpty(_active.planLabel) ? _active.displayName : _active.planLabel,
                compareGroup = _active.compareGroup ?? string.Empty,
                initialPeople = _state.initialPeople,
                evacuatedPeople = _state.evacuatedPeople,
                durationMinutes = _state.simulationTime,
                evacuationRate = _state.initialPeople > 0 ? (float)_state.evacuatedPeople / _state.initialPeople : 0f,
                peakBottleneckRatio = _peakRatio,
                peakBottleneckZoneId = _peakZoneId,
                completed = _state.state == EvacuationRunState.Completed
            };
        }

        public bool EnterReplay()
        {
            if (!EnsureActive()) return false;
            if (_state.state != EvacuationRunState.Paused && _state.state != EvacuationRunState.Completed)
                return false;
            if (_replayFrames.Count < 2) return false;
            IsReplaying = true;
            SetReplayNormalized(1f);
            return true;
        }

        public void SetReplayNormalized(float t)
        {
            if (!IsReplaying || _replayFrames.Count == 0) return;
            ReplayNormalized = Mathf.Clamp01(t);
            int idx = Mathf.Clamp(Mathf.RoundToInt(ReplayNormalized * (_replayFrames.Count - 1)), 0, _replayFrames.Count - 1);
            var f = _replayFrames[idx];
            _state.simulationTime = f.simulationTime;
            _state.evacuatedPeople = f.evacuatedPeople;
            _state.remainingPeople = f.remainingPeople;
            _state.progress = f.progress;
            _state.bottleneckZoneId = f.bottleneckZoneId;
            _state.bottleneckRatio = f.bottleneckRatio;
            _state.isCongested = f.isCongested;
            RaiseChanged();
        }

        public void ExitReplay()
        {
            if (!IsReplaying) return;
            IsReplaying = false;
            if (_replayFrames.Count > 0)
            {
                var last = _replayFrames[_replayFrames.Count - 1];
                _state.simulationTime = last.simulationTime;
                _state.evacuatedPeople = last.evacuatedPeople;
                _state.remainingPeople = last.remainingPeople;
                _state.progress = last.progress;
                _state.bottleneckZoneId = last.bottleneckZoneId;
                _state.bottleneckRatio = last.bottleneckRatio;
                _state.isCongested = last.isCongested;
            }
            RaiseChanged();
        }

        public EvacuationPlanComparison CompareFirePlans(string baseId = "E3_FIRE_CONCOURSE_BASE", string optId = "E4_FIRE_CONCOURSE_OPT")
        {
            var baseSummary = SimulateDeterministicSummary(baseId);
            var optSummary = SimulateDeterministicSummary(optId);
            if (baseSummary == null || optSummary == null) return null;

            float timeSaved = baseSummary.durationMinutes > 0f
                ? (baseSummary.durationMinutes - optSummary.durationMinutes) / baseSummary.durationMinutes * 100f
                : 0f;
            float peakDelta = optSummary.peakBottleneckRatio - baseSummary.peakBottleneckRatio;

            var comp = new EvacuationPlanComparison
            {
                BaseSummary = baseSummary,
                OptSummary = optSummary,
                TimeSavedPercent = timeSaved,
                PeakCongestionDelta = peakDelta,
                RecommendationText = string.Format(
                    "优化建议：采用“{0}”后，疏散耗时由 {1:F2} 分降至 {2:F2} 分（缩短 {3:F1}%），峰值拥堵比由 {4:F2} 降至 {5:F2}（{6:+0.00;-0.00;0.00}）。建议火情封控 Z_CHECK 时同步开启东西双广场联动分流。",
                    optSummary.planLabel, baseSummary.durationMinutes, optSummary.durationMinutes,
                    timeSaved, baseSummary.peakBottleneckRatio, optSummary.peakBottleneckRatio, peakDelta)
            };
            LastComparison = comp;
            return comp;
        }

        private EvacuationScenarioSummary SimulateDeterministicSummary(string scenarioId)
        {
            EvacuationScenarioSummary cached;
            if (_summaries.TryGetValue(scenarioId, out cached) && cached.completed)
                return cached;

            EvacuationScenario sc = null;
            for (int i = 0; i < _scenarios.Count; i++)
            {
                if (_scenarios[i].id == scenarioId) { sc = _scenarios[i]; break; }
            }
            if (sc == null) return null;

            double rem = sc.initialPeople;
            double simMin = 0.0;
            const double dt = 0.05;
            float peak = sc.effectiveQueueCapacity > 0f ? (float)(rem / sc.effectiveQueueCapacity) : 0f;
            while (rem > 1e-4 && simMin < 120.0)
            {
                double maxPass = sc.channelCapacityPerMin * dt;
                if (maxPass >= rem - 1e-4)
                {
                    simMin += sc.channelCapacityPerMin > 0f ? (rem / sc.channelCapacityPerMin) : 0.0;
                    rem = 0.0;
                    break;
                }
                rem -= maxPass;
                simMin += dt;
            }
            var summary = new EvacuationScenarioSummary
            {
                scenarioId = sc.id,
                planLabel = string.IsNullOrEmpty(sc.planLabel) ? sc.displayName : sc.planLabel,
                compareGroup = sc.compareGroup ?? string.Empty,
                initialPeople = sc.initialPeople,
                evacuatedPeople = sc.initialPeople,
                durationMinutes = (float)simMin,
                evacuationRate = 1f,
                peakBottleneckRatio = peak,
                peakBottleneckZoneId = !string.IsNullOrEmpty(sc.restrictedZoneId) ? sc.restrictedZoneId : sc.eventZoneId,
                completed = true
            };
            _summaries[sc.id] = summary;
            return summary;
        }

        /// <summary>供自动化验收脚本隔离导出路径，避免测试污染用户交付目录。</summary>
        public static string TestExportDirOverride;

        public bool ExportCurrentToCsv(out string filePath, out string error)
        {
            filePath = null;
            error = null;
            if (_active == null || _replayFrames.Count == 0)
            {
                error = "当前情景尚无推演轨迹数据，请先开始推演后再导出。";
                return false;
            }

            try
            {
                string dir = HubPaths.ResolveExportDirectory("EvacuationExports", TestExportDirOverride);
                string fileName = string.Format("evac_{0}_{1}.csv", _active.id, DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                filePath = Path.Combine(dir, fileName);

                var sb = new StringBuilder();
                sb.AppendLine("simulationTime,evacuatedPeople,remainingPeople,progress,bottleneckZoneId,bottleneckRatio,isCongested");
                for (int i = 0; i < _replayFrames.Count; i++)
                {
                    var f = _replayFrames[i];
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "{0:F3},{1},{2},{3:F4},{4},{5:F4},{6}",
                        f.simulationTime, f.evacuatedPeople, f.remainingPeople, f.progress,
                        string.IsNullOrEmpty(f.bottleneckZoneId) ? "无" : f.bottleneckZoneId,
                        f.bottleneckRatio, f.isCongested));
                }

                if (LastComparison != null)
                {
                    sb.AppendLine();
                    sb.AppendLine("compareScenario,planLabel,durationMinutes,evacuationRate,peakBottleneckRatio");
                    var b = LastComparison.BaseSummary;
                    var o = LastComparison.OptSummary;
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2:F2},{3:F3},{4:F3}",
                        b.scenarioId, b.planLabel, b.durationMinutes, b.evacuationRate, b.peakBottleneckRatio));
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2:F2},{3:F3},{4:F3}",
                        o.scenarioId, o.planLabel, o.durationMinutes, o.evacuationRate, o.peakBottleneckRatio));
                }

                File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(false));
                Debug.Log("[Evacuation] 导出结果成功：" + filePath);
                return true;
            }
            catch (Exception ex)
            {
                error = "导出 CSV 失败：" + ex.Message;
                Debug.LogError("[Evacuation] " + error);
                return false;
            }
        }
    }
}
