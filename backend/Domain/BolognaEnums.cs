namespace SelcukSDS.Api.Domain;

public enum CourseType { Compulsory, Elective }

public enum OutcomeSetSource { Bologna, Manual }

public enum ImportBatchStatus { Fetching, Ready, Applied, Discarded }

public enum ImportChangeKind { New, Changed, Unchanged, Removed }

public enum ImportDetailStatus { Pending, Fetched, Failed, NotApplicable }

public enum ImportDecision { Pending, Approved, Rejected }
