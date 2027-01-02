using SmartStudyPlanner.Core.Risk.Contracts;
using SmartStudyPlanner.Core.Risk.Models;
using SmartStudyPlanner.Models;

namespace SmartStudyPlanner.Services
{
    /// <summary>Builds the item a list row and a study session both need. Every way into a study session goes
    /// through here, so the session log always carries the prediction, also for tasks outside the Top 5.</summary>
    public sealed class TaskDashboardItemFactory
    {
        private readonly IDecisionEngine _engine;
        private readonly IRiskAnalyzer _riskAnalyzer;

        public TaskDashboardItemFactory(IDecisionEngine engine, IRiskAnalyzer riskAnalyzer)
        {
            _engine = engine;
            _riskAnalyzer = riskAnalyzer;
        }

        /// <summary>The suggestion as one phrase. The engine answers with a length, with 0, or with a sentence.</summary>
        internal static string TimeLine(string suggestion, TaskDisplayStatus status)
        {
            if (suggestion == "0 phút") return status == TaskDisplayStatus.Overdue ? "Chưa được xếp lịch" : "Không cần thêm giờ";
            return suggestion.StartsWith("Đã đạt mục tiêu") ? "Đã đạt mục tiêu" : $"Cần thêm {suggestion}";
        }

        /// <param name="knownRisk">Risk that was already computed. Without it the risk is computed here.</param>
        public TaskDashboardItem Create(StudyTask task, MonHoc subject, TaskDisplayStatus status, RiskAssessment? knownRisk = null)
        {
            var risk = knownRisk ?? _riskAnalyzer.Assess(task, subject);
            var prediction = _engine.PredictStudyMinutes(task, subject);
            return new TaskDashboardItem
            {
                TenMonHoc = subject.TenMonHoc,
                TenTask = task.TenTask,
                HanChot = task.HanChot,
                DiemUuTien = task.DiemUuTien,
                MucDoCanhBao = TaskStatusPresentation.Label(status),
                TrangThaiHienThi = status,
                ThoiGianGoiY = TimeLine(prediction.IsMLPrediction ? $"{prediction.Minutes} phút" : _engine.SuggestStudyTime(task), status),
                TaskGoc = task,
                MonHocGoc = subject,
                IsMLPrediction = prediction.IsMLPrediction,
                // DFD-9a: log what was predicted, on BOTH branches. On the rejected branch
                // (confidence < 0.6) the predictor returns the formula estimate with
                // IsMLPrediction=false — that population is exactly the one needed to tell
                // whether the threshold sits in the right place, so it must not be dropped.
                PredictedMinutes = prediction.Minutes,
                Confidence = prediction.Confidence,
                MucDoRuiRo = risk.DisplayLabel,
                RiskScore = risk.Score
            };
        }
    }
}
