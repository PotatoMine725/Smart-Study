using Microsoft.Extensions.DependencyInjection;
using SmartStudyPlanner.Core.ML.Contracts;
using SmartStudyPlanner.Core.Parsing.Contracts;
using SmartStudyPlanner.Core.Risk;
using SmartStudyPlanner.Core.Risk.Contracts;
using SmartStudyPlanner.Core.Parsing.Orchestrators;
using SmartStudyPlanner.Data;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Infrastructure.Persistence.SQLite.Repositories;
using SmartStudyPlanner.Services.Analytics;
using SmartStudyPlanner.Services.ML;
using SmartStudyPlanner.Services.Pipeline;
using SmartStudyPlanner.Services.Pipeline.Stages;
using SmartStudyPlanner.Services.Soe;
using SmartStudyPlanner.Services.Strategies;
using SmartStudyPlanner.Services.Telemetry;

namespace SmartStudyPlanner.Services
{
    /// <summary>
    /// Composition root tạm thời cho WPF app.
    /// Đăng ký toàn bộ service theo mô hình DI để tránh new trực tiếp trong ViewModel.
    /// </summary>
    public static class ServiceLocator
    {
        private static ServiceProvider? _provider;

        public static ServiceProvider Provider => _provider ??= BuildProvider();

        public static void Configure()
        {
            _provider = BuildProvider();
        }

        public static T Get<T>() where T : notnull => Provider.GetRequiredService<T>();

        /// <summary>
        /// G3-1 kill switch (owner ruling Q-3, docs/plans/2026-11-05-g3-1-soe-wiring-decision.md): the only place
        /// that decides whether schedules go through the optimizer. Code-level on purpose, no user-visible toggle.
        /// </summary>
        internal static bool ScheduleOptimizerEnabled => true;

        private static ServiceProvider BuildProvider() => BuildServices(ScheduleOptimizerEnabled).BuildServiceProvider();

        private static System.Windows.Controls.Page CreatePage(NavigationRequest request, SmartStudyPlanner.Models.HocKy semester)
            => request.Page switch
            {
                AppPage.Subjects => new QuanLyMonHocPage(semester),
                AppPage.Tasks => new QuanLyTaskPage(semester, request.SubjectId),
                AppPage.Workload => new SmartStudyPlanner.Views.WorkloadBalancerPage(semester),
                AppPage.Analytics => new AnalyticsPage(semester),
                _ => new DashboardPage(semester)
            };

        /// <summary>The production registrations. Internal so a test can check them without starting the app.</summary>
        internal static ServiceCollection BuildServices(bool scheduleOptimizerEnabled)
        {
            var services = new ServiceCollection();

            // Một instance duy nhất: DeviceIdentity cache sau lần đọc đầu, nên toàn app
            // chỉ tốn 1 lần đọc file. Đăng ký luôn để FocusViewModel (ctor production)
            // resolve đúng instance này thay vì tự dựng cái thứ hai.
            var deviceIdentity = new DeviceIdentity();
            services.AddSingleton(deviceIdentity);

            // Registration này hiện KHÔNG có ai resolve (đã grep: 0 hit cho
            // Get<AppDbContext>) — nhưng nó vẫn reachable, nên wire luôn DeviceIdProvider.
            // Nếu để container tự dựng qua ctor rỗng thì ai đó resolve nó sau này sẽ âm
            // thầm đóng dấu device id dẫn xuất, trong khi mọi write khác dùng bản persist.
            services.AddSingleton(_ => new AppDbContext { DeviceIdProvider = deviceIdentity.GetId });

            // Repository abstractions (Slice 4 seam + StudyRepository split).
            // Mỗi repo nhận factory để chỉ instantiate context khi cần (tránh lifecycle conflict với singleton AppDbContext).
            Func<AppDbContext> ctxFactory = () => new AppDbContext { DeviceIdProvider = deviceIdentity.GetId };
            services.AddSingleton<IStudyTaskRepository>(_ => new SqliteStudyTaskRepository(ctxFactory));
            services.AddSingleton<IStudyLogRepository>(_ => new SqliteStudyLogRepository(ctxFactory));
            services.AddSingleton<IMonHocRepository>(_ => new SqliteMonHocRepository(ctxFactory));
            services.AddSingleton<IUserStatsRepository>(_ => new SqliteUserStatsRepository(ctxFactory));
            services.AddSingleton<IHocKyRepository>(_ => new SqliteHocKyRepository(ctxFactory));
            services.AddSingleton<ITaskEditorRepository>(_ => new SqliteTaskEditorRepository(ctxFactory));
            services.AddSingleton<IDifficultyLabelLogRepository>(_ => new SqliteDifficultyLabelLogRepository(ctxFactory));
            services.AddSingleton<IWeightChangeLogRepository>(_ => new SqliteWeightChangeLogRepository(ctxFactory));
            services.AddSingleton<IStudyTimeOutcomeLogRepository>(_ => new SqliteStudyTimeOutcomeLogRepository(ctxFactory));
            services.AddSingleton<IStudyTimeTrainingDataSource>(sp =>
                new StudyTimeTrainingDataSource(sp.GetRequiredService<IStudyTimeOutcomeLogRepository>()));

            services.AddSingleton<IClock, SystemClock>();

            services.AddSingleton(_ => new AppNavigationService(CreatePage, () => new SetupPage()));
            services.AddSingleton<INavigationService>(sp => sp.GetRequiredService<AppNavigationService>());
            services.AddSingleton(_ => new SmartStudyPlanner.ViewModels.TaskEditorHost(
                (semester, subject) => new SmartStudyPlanner.ViewModels.QuanLyTaskViewModel(semester, subject),
                semester => new SmartStudyPlanner.ViewModels.QuanLyMonHocViewModel(semester)));
            services.AddSingleton<SmartStudyPlanner.ViewModels.ShellViewModel>();

            // Streak: store I/O tách khỏi luật streak (test seam). Production ghi đúng
            // BaseDirectory/streak_data.json như bản static cũ; test inject InMemoryStreakStore.
            services.AddSingleton<IStreakStore>(_ => new JsonFileStreakStore(
                System.IO.Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, "streak_data.json")));
            services.AddSingleton<IStreakManager>(sp =>
                new StreakManager(sp.GetRequiredService<IStreakStore>(), sp.GetRequiredService<IClock>()));

            services.AddSingleton<ITaskTypeWeightProvider, DefaultTaskTypeWeightProvider>();
            services.AddSingleton<WeightConfig>(_ => WeightConfigStore.Load());
            services.AddSingleton<IDecisionEngine, DecisionEngineService>();
            if (scheduleOptimizerEnabled)
            {
                services.AddSingleton<WorkloadServiceImpl>();
                // new SoeWeights(): the ratified defaults (G3 weight governance).
                services.AddSingleton<IScheduleOptimizer>(_ => new ScheduleOptimizer(
                    new IOptimizerStage[] { new LoadRebalanceStage() },
                    new ConstraintValidator(),
                    new ObjectiveEvaluator(),
                    new SoeWeights()));
                services.AddSingleton<IOptimizerRunLogWriter>(_ => new OptimizerRunLogWriter(ctxFactory));
                services.AddSingleton(sp => new OptimizerRunTelemetry(sp.GetRequiredService<IOptimizerRunLogWriter>()));
                services.AddSingleton<IWorkloadService, OptimizingWorkloadService>();
            }
            else
            {
                services.AddSingleton<IWorkloadService, WorkloadServiceImpl>();
            }
            services.AddSingleton<IRiskAnalyzer, RiskOrchestrator>();
            services.AddSingleton<TaskDashboardItemFactory>();
            services.AddSingleton<StudyStarter>();

            services.AddSingleton<IModelStorageProvider, LocalModelStorageProvider>();
            services.AddSingleton<IMLModelManager, MLModelManager>();
            services.AddSingleton<IStudyTimePredictor, StudyTimePredictorService>();

            // M8-B WeightOptimizer (Slice 7). Rule-based, đọc UserStatsSnapshot; DI tự inject vào
            // DecisionEngineService/SchedulingOrchestrator qua optional ctor param.
            services.AddSingleton<IWeightOptimizerService>(sp =>
                new SmartStudyPlanner.Services.ML.WeightOptimizer.WeightOptimizerService(
                    sp.GetRequiredService<IUserStatsRepository>(),
                    sp.GetRequiredService<IClock>()));

            // M8-A TextClassifier (Slice 6 wiring). Manager owns its own text_classifier.zip paths.
            services.AddSingleton<ITextClassifierModelManager>(_ => new TextClassifierModelManager());
            services.AddSingleton<IIntentClassifierService, TextClassifierService>();
            services.AddSingleton<IMlConfidencePolicy, DefaultMlConfidencePolicy>();
            services.AddSingleton<IIntentClassifier>(sp =>
                new IntentClassifierAdapter(
                    sp.GetRequiredService<IIntentClassifierService>(),
                    sp.GetRequiredService<IMlConfidencePolicy>()));

            // Parser now consumes the classifier through the adapter. Offline-first: if the model is
            // absent/unloaded the adapter returns null and the orchestrator is byte-equal to heuristic.
            services.AddSingleton<IParsingOrchestrator>(sp =>
                new ParsingOrchestrator(
                    sp.GetRequiredService<IClock>(),
                    sp.GetRequiredService<IIntentClassifier>()));

            services.AddSingleton<IPipelineStage, ParseInputStage>();
            services.AddSingleton<IPipelineStage, PrioritizeStage>();
            services.AddSingleton<IPipelineStage, BalanceWorkloadStage>();
            services.AddSingleton<IPipelineStage, AssessRiskStage>();
            services.AddSingleton<IPipelineStage, AdaptStage>();
            services.AddSingleton<IPipelineOrchestrator, PipelineOrchestrator>();
            services.AddSingleton<IStudyAnalytics, StudyAnalyticsService>();
            services.AddSingleton<IStudyTelemetry, DebugStudyTelemetry>();
            services.AddSingleton<IOutcomeMaturationService>(sp =>
                new OutcomeMaturationService(
                    sp.GetRequiredService<IWeightChangeLogRepository>(),
                    sp.GetRequiredService<IStudyTaskRepository>()));

            return services;
        }
    }
}
