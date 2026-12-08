export type OrgRole = 'FacultyManagement' | 'DepartmentHead';

export type StaffRole = 'Responsible' | 'Assistant';

export type TermSeason = 'Fall' | 'Spring' | 'Summer';

export type TermStatus = 'Draft' | 'Active' | 'Closed' | 'Archived';

export type PasswordResetStatus = 'Pending' | 'Approved' | 'Rejected';

export type ExamType = 'Midterm' | 'Final' | 'Makeup';

export type EvaluationType = 'MultipleChoice' | 'OpenEnded';

export type MatchType = 'Exact' | 'Fuzzy' | 'Manual' | 'Unmatched';

export interface UserInfoDto {
  id: number;
  personnelId: string;
  fullName: string;
  email: string;
  title?: string | null;
  homeDepartmentId?: number | null;
  homeDepartmentName?: string | null;
  mustChangePassword: boolean;
  isFacultyManagement: boolean;
}

export interface LoginResponse {
  token: string;
  expiresAt: string;
  mustChangePassword: boolean;
  user: UserInfoDto;
}

export interface ExamSummaryDto {
  id: number;
  offeringId: number;
  courseCode: string;
  courseName: string;
  academicYear: string;
  examType: ExamType;
  evaluationType: EvaluationType;
  maxScore: number;
  questionCount: number;
  bookletCount: number;
  distributePointsDynamically: boolean;
  allowMultipleCorrectOptions: boolean;
  currentStep: number;
  isCompleted: boolean;
  studentCount: number;
  opticalRecordCount: number;
  matchedCount: number;
  unmatchedCount: number;
  questionKeyCount: number;
}

export interface ExamStudentDto {
  id: number;
  studentNumber: string;
  fullName: string;
  rawScore?: number | null;
  projectScore: number;
  bonusScore: number;
  manualAdjustment: number;
  finalExamScore?: number | null;
  matchedBookletType?: string | null;
  matchType?: MatchType | null;
}

export interface OpticalPreviewItemDto {
  id: number;
  lineNumber: number;
  rawLine: string;
  parsedStudentNumber: string;
  parsedName: string;
  parsedExamType: string;
  bookletType: string;
  rawAnswers: string;
  matchedExamStudentId?: number | null;
  matchedStudentNumber?: string | null;
  matchedStudentName?: string | null;
  matchType: MatchType;
}

export interface UploadFilesResponse {
  examId: number;
  currentStep: number;
  importedStudentCount: number;
  importedOpticalCount: number;
  students: ExamStudentDto[];
  opticalPreview: OpticalPreviewItemDto[];
}

export interface ExamQuestionDto {
  id: number;
  bookletType: string;
  questionNumber: number;
  pointValue: number;
  correctOptions: string;
}

export interface AnswerKeyResponse {
  examId: number;
  maxScore: number;
  questionCount: number;
  bookletCount: number;
  distributePointsDynamically: boolean;
  allowMultipleCorrectOptions: boolean;
  currentStep: number;
  questions: ExamQuestionDto[];
}

export interface MatchingSummaryResponse {
  examId: number;
  currentStep: number;
  totalStudents: number;
  totalOpticalRecords: number;
  exactMatchCount: number;
  fuzzyMatchCount: number;
  manualMatchCount: number;
  unmatchedOpticalCount: number;
  unmatchedStudentCount: number;
  opticalRecords: OpticalPreviewItemDto[];
  students: ExamStudentDto[];
}

export interface ScoresOverviewResponse {
  examId: number;
  maxScore: number;
  currentStep: number;
  studentCount: number;
  averageFinalScore: number;
  students: ExamStudentDto[];
}

export interface LearningOutcomeDto {
  id: number;
  courseId: number;
  description: string;
  mappedQuestionNumbers: number[];
}

export interface BolognaCourseOutcomesResponse {
  courseCode: string;
  courseName: string;
  sourceUrl: string;
  fetchedFromLivePortal: boolean;
  outcomes: string[];
}

export interface HistogramBucketDto {
  label: string;
  minInclusive: number;
  maxInclusive: number;
  count: number;
  percentage: number;
}

export interface OptionDistributionDto {
  option: string;
  count: number;
  percentage: number;
  isCorrect: boolean;
}

export interface QuestionAnalysisDto {
  questionNumber: number;
  pointValue: number;
  correctOptions: string;
  correctCount: number;
  incorrectCount: number;
  emptyCount: number;
  accuracyRate: number;
  optionDistribution: OptionDistributionDto[];
}

export interface LearningOutcomeAnalysisDto {
  id: number;
  description: string;
  mappedQuestionNumbers: number[];
  successRate: number;
}

export interface StudentQuestionAnswerDto {
  questionNumber: number;
  givenAnswer: string;
  correctOptions: string;
  isCorrect: boolean;
  isEmpty: boolean;
  earnedPoints: number;
  maxPoints: number;
}

export interface StudentExamDetailDto {
  studentId: number;
  studentNumber: string;
  fullName: string;
  bookletType?: string | null;
  matchType?: MatchType | null;
  correctCount: number;
  incorrectCount: number;
  emptyCount: number;
  rawScore: number;
  projectScore: number;
  bonusScore: number;
  manualAdjustment: number;
  finalExamScore: number;
  answers: StudentQuestionAnswerDto[];
}

export interface ExamAnalysisResponse {
  examId: number;
  offeringId: number;
  courseCode: string;
  courseName: string;
  academicYear: string;
  examType: ExamType;
  evaluationType?: EvaluationType;
  maxScore: number;
  questionCount: number;
  isCompleted: boolean;
  totalStudents: number;
  participatedStudents: number;
  averageScore: number;
  successRate: number;
  medianScore: number;
  standardDeviation: number;
  minScore: number;
  maxScoreAchieved: number;
  histogram: HistogramBucketDto[];
  questions: QuestionAnalysisDto[];
  learningOutcomes: LearningOutcomeAnalysisDto[];
  selectedStudent?: StudentExamDetailDto | null;
  students: StudentExamDetailDto[];
}

export interface TermStudentEvaluationDto {
  studentNumber: string;
  fullName: string;
  midtermScore?: number | null;
  finalScore?: number | null;
  makeupScore?: number | null;
  effectiveFinalScore: number;
  usedMakeup: boolean;
  termScore: number;
  letterGrade: string;
  status: string;
}

export interface LetterGradeDistributionDto {
  letter: string;
  min: number;
  max: number;
  count: number;
  percentage: number;
}

export interface TermEvaluationResponse {
  offeringId: number;
  courseCode: string;
  courseName: string;
  academicYear: string;
  midtermWeight: number;
  finalWeight: number;
  makeupWeight: number;
  hasMidterm: boolean;
  hasFinal: boolean;
  hasMakeup: boolean;
  totalStudents: number;
  classAverage: number;
  passRate: number;
  letterGradeDistribution: LetterGradeDistributionDto[];
  students: TermStudentEvaluationDto[];
}

export interface PasswordResetRequestDto {
  id: number;
  userId: number;
  userFullName: string;
  userEmail: string;
  personnelId: string;
  homeDepartmentId?: number | null;
  requestDate: string;
  status: PasswordResetStatus;
  processedByUserId?: number | null;
  processedByFullName?: string | null;
  processedAt?: string | null;
}

export interface PasswordResetApprovalResponse {
  request: PasswordResetRequestDto;
  temporaryPassword: string;
  expiresAt: string;
}

export interface UserDto {
  id: number;
  personnelId: string;
  fullName: string;
  title?: string | null;
  email: string;
  homeDepartmentId?: number | null;
  homeDepartmentName?: string | null;
  isActive: boolean;
  mustChangePassword: boolean;
  createdAt: string;
  isFacultyManagement: boolean;
  headOfDepartmentIds: number[];
}

export interface UserDirectoryItemDto {
  id: number;
  fullName: string;
  title?: string | null;
  email: string;
  homeDepartmentId?: number | null;
  homeDepartmentName?: string | null;
}

export interface SaveUserRequest {
  personnelId: string;
  fullName: string;
  title?: string | null;
  email: string;
  homeDepartmentId: number;
}

export interface CreateUserResponse {
  user: UserDto;
  temporaryPassword: string;
  temporaryPasswordExpiresAt: string;
}

export interface TemporaryPasswordResponse {
  userId: number;
  temporaryPassword: string;
  expiresAt: string;
}

// ---------- Organizasyon ----------

export interface DepartmentDto {
  id: number;
  code: string;
  name: string;
  isActive: boolean;
  headUserId?: number | null;
  headFullName?: string | null;
}

export interface DepartmentRefDto {
  id: number;
  code: string;
  name: string;
}

export interface SaveDepartmentRequest {
  code: string;
  name: string;
  isActive: boolean;
}

export interface TermDto {
  id: number;
  academicYear: string;
  season: TermSeason;
  status: TermStatus;
  startDate: string;
  endDate: string;
  label: string;
}

export interface CreateTermRequest {
  academicYear: string;
  season: TermSeason;
  startDate: string;
  endDate: string;
}

export interface RoleAssignmentDto {
  id: number;
  userId: number;
  userFullName: string;
  role: OrgRole;
  departmentId?: number | null;
  departmentName?: string | null;
  assignedAt: string;
  revokedAt?: string | null;
}

export interface AssignRoleRequest {
  userId: number;
  role: OrgRole;
  departmentId?: number | null;
}

export interface CatalogCourseDto {
  id: number;
  departmentId: number;
  departmentName: string;
  courseCode: string;
  courseName: string;
  semester?: number | null;
  credit?: number | null;
  ects?: number | null;
  offeringCount: number;
}

export interface SaveCatalogCourseRequest {
  departmentId: number;
  courseCode: string;
  courseName: string;
  semester?: number | null;
  credit?: number | null;
  ects?: number | null;
}

export interface StaffMemberDto {
  id: number;
  userId: number;
  fullName: string;
  title?: string | null;
  email: string;
  role: StaffRole;
  assignedAt: string;
}

export interface OfferingDto {
  id: number;
  courseId: number;
  courseCode: string;
  courseName: string;
  departmentId: number;
  departmentName: string;
  termId: number;
  academicYear: string;
  season: TermSeason;
  termStatus: TermStatus;
  staff: StaffMemberDto[];
  examCount: number;
}

export interface MyOfferingDto {
  offeringId: number;
  courseCode: string;
  courseName: string;
  termId: number;
  academicYear: string;
  season: TermSeason;
  termStatus: TermStatus;
  role: StaffRole;
}

export interface MeProfileDto {
  user: UserInfoDto;
  isFacultyManagement: boolean;
  headOfDepartments: DepartmentRefDto[];
  offerings: MyOfferingDto[];
}

export interface AuditLogDto {
  id: number;
  occurredAt: string;
  actorUserId?: number | null;
  actorFullName?: string | null;
  action: string;
  entityType: string;
  entityId: string;
  departmentId?: number | null;
  oldValuesJson?: string | null;
  newValuesJson?: string | null;
  reason?: string | null;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface LetterGradeRangeDto {
  letter: string;
  min: number;
  max: number;
}

export interface GradingRuleDto {
  id: number;
  schemeName: string;
  midtermWeight: number;
  finalWeight: number;
  makeupWeight: number;
  letterGradeRanges: LetterGradeRangeDto[];
}

export interface OpticalFormTemplateDto {
  id: number;
  name: string;
  isActive: boolean;
  studentNoStart: number;
  studentNoEnd: number;
  examTypeCol: number;
  fullNameStart: number;
  fullNameEnd: number;
  bookletCol: number;
  answersStart: number;
  questionCount: number;
  answersEnd: number;
}

export interface OpticalFormSettingsDto {
  id: number;
  name?: string;
  isActive?: boolean;
  studentNoStart: number;
  studentNoEnd: number;
  examTypeCol?: number;
  examTypeStart: number;
  examTypeEnd: number;
  fullNameStart: number;
  fullNameEnd: number;
  bookletCol?: number;
  bookletStart: number;
  bookletEnd: number;
  answersStart: number;
  questionCount?: number;
  answersEnd?: number;
}

export interface BreadcrumbItem {
  label: string;
  to?: string;
}
