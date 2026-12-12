using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<PasswordResetRequest> PasswordResetRequests => Set<PasswordResetRequest>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<OpticalFormSetting> OpticalFormSettings => Set<OpticalFormSetting>();
    public DbSet<GradingRule> GradingRules => Set<GradingRule>();
    public DbSet<Exam> Exams => Set<Exam>();
    public DbSet<ExamQuestion> ExamQuestions => Set<ExamQuestion>();
    public DbSet<ExamStudent> ExamStudents => Set<ExamStudent>();
    public DbSet<OpticalRecord> OpticalRecords => Set<OpticalRecord>();
    public DbSet<LearningOutcome> LearningOutcomes => Set<LearningOutcome>();
    public DbSet<LearningOutcomeSet> LearningOutcomeSets => Set<LearningOutcomeSet>();
    public DbSet<ExamOutcomeMapping> ExamOutcomeMappings => Set<ExamOutcomeMapping>();
    public DbSet<ScoreChange> ScoreChanges => Set<ScoreChange>();
    public DbSet<BolognaImportBatch> BolognaImportBatches => Set<BolognaImportBatch>();
    public DbSet<BolognaImportItem> BolognaImportItems => Set<BolognaImportItem>();
    public DbSet<Faculty> Faculties => Set<Faculty>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<AcademicTerm> AcademicTerms => Set<AcademicTerm>();
    public DbSet<UserRoleAssignment> UserRoleAssignments => Set<UserRoleAssignment>();
    public DbSet<CourseOffering> CourseOfferings => Set<CourseOffering>();
    public DbSet<OfferingStaff> OfferingStaff => Set<OfferingStaff>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<AiInvocation> AiInvocations => Set<AiInvocation>();
    public DbSet<ImprovementSuggestion> ImprovementSuggestions => Set<ImprovementSuggestion>();
    public DbSet<AssessmentPlan> AssessmentPlans => Set<AssessmentPlan>();
    public DbSet<AssessmentComponent> AssessmentComponents => Set<AssessmentComponent>();
    public DbSet<ComponentScore> ComponentScores => Set<ComponentScore>();
    public DbSet<ImprovementAction> ImprovementActions => Set<ImprovementAction>();
    public DbSet<QuestionBankItem> QuestionBankItems => Set<QuestionBankItem>();
    public DbSet<QuestionBankUsage> QuestionBankUsages => Set<QuestionBankUsage>();
    public DbSet<ErrorLog> ErrorLogs => Set<ErrorLog>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<GradingRuleHistory> GradingRuleHistory => Set<GradingRuleHistory>();
    public DbSet<CourseReport> CourseReports => Set<CourseReport>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
