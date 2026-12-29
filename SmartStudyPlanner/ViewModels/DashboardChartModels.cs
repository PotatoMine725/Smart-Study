namespace SmartStudyPlanner.ViewModels
{
    /// <summary>
    /// One slice of the status donut chart.
    /// Key is a TaskDisplayStatus name — resolved to SeverityXxx brush by TaskStatusPresentation.BrushKey.
    /// </summary>
    public sealed record StatusSegment(string Key, string Label, int Count);

    /// <summary>
    /// Per-subject time data for the grouped bar chart (Band A right).
    /// Expected and Actual are in minutes.
    /// </summary>
    public sealed record SubjectTimeProgress(string Subject, double Expected, double Actual);

    /// <summary>
    /// Per-subject task-count data for the horizontal bar chart (Band B left).
    /// </summary>
    public sealed record SubjectWorkload(string Subject, int Count);

    /// <summary>One part of today's schedule. The ID is the task it belongs to.</summary>
    public sealed record StudyPart(System.Guid TaskId, string Title, string Subject, string Minutes, string Due, string Status);

    public sealed record SubjectAdvice(System.Guid SubjectId, string Subject, string Text);
}
