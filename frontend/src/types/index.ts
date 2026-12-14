export type OrgRole = 'FacultyManagement' | 'DepartmentHead';

export type StaffRole = 'Responsible' | 'Assistant';

export type TermSeason = 'Fall' | 'Spring' | 'Summer';

export type TermStatus = 'Draft' | 'Active' | 'Closed' | 'Archived';

export type PasswordResetStatus = 'Pending' | 'Approved' | 'Rejected';

export type ExamType = 'Midterm' | 'Final' | 'Makeup';

export type EvaluationType = 'MultipleChoice' | 'OpenEnded' | 'Mixed';

export type MatchType = 'Exact' | 'Fuzzy' | 'Manual' | 'Unmatched' | 'FuzzyPending';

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
  /** Bilgi İşlem Yöneticisi (Sistem Admini): teknik yönetim, akademik yetki yok. */
  isSystemAdmin?: boolean;
  /** İlk giriş turunda "Bir daha gösterme" seçildi; tur kendiliğinden açılmaz. */
  onboardingTourHidden?: boolean;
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
  answerKeyApproved?: boolean;
  bookletMappingConfirmed?: boolean;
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
  isAnswerKeyRow?: boolean;
}

export interface UploadFilesResponse {
  examId: number;
  currentStep: number;
  importedStudentCount: number;
  importedOpticalCount: number;
  students: ExamStudentDto[];
  opticalPreview: OpticalPreviewItemDto[];
  /** Classic exam: number of "Soru N" columns read from the list (per-question points are stored). */
  detectedQuestionCount?: number | null;
  warnings?: string[] | null;
}

export interface ExamQuestionDto {
  id: number;
  bookletType: string;
  questionNumber: number;
  pointValue: number;
  correctOptions: string;
  isCancelled?: boolean;
  canonicalQuestionNumber?: number | null;
  optionMap?: string | null;
  /** Karma sınavda klasik soru. */
  isOpenEnded?: boolean;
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
  approved?: boolean;
  approvedAt?: string | null;
  bookletMappingConfirmed?: boolean;
}

export interface BookletQuestionMappingDto {
  bookletType: string;
  questionNumber: number;
  canonicalQuestionNumber: number;
  optionMap: string;
}

export interface BookletMappingResponse {
  examId: number;
  bookletCount: number;
  questionCount: number;
  confirmed: boolean;
  confirmedAt?: string | null;
  confirmedBy?: string | null;
  items: BookletQuestionMappingDto[];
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
  pendingMatchCount?: number;
  answerKeyRowCount?: number;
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
  code: string;
  orderNo: number;
  description: string;
  mappedQuestionNumbers: number[];
  questionLinks?: QuestionLinkDto[] | null;
}

/** Effective question→outcome link: relation and share (%) of the question's points. */
export interface QuestionLinkDto {
  questionNumber: number;
  relation: 'Primary' | 'Secondary';
  share: number;
  isDefaultShare: boolean;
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
  multiMarkCount?: number;
  isCancelled?: boolean;
  /** Madde güçlük indeksi p (0–1); yetersiz veride null. */
  difficultyIndex?: number | null;
  /** Ayırt edicilik D = p(üst %27) − p(alt %27); yetersiz veride null. */
  discriminationIndex?: number | null;
  itemQuality?: string | null;
}

export interface LearningOutcomeAnalysisDto {
  id: number;
  description: string;
  mappedQuestionNumbers: number[];
  successRate: number;
  /** Points this outcome measures (question points × share). */
  measuredPoints?: number;
  questionLinks?: QuestionLinkDto[] | null;
  /** Çıktı başarı eşiğine ulaşıldı mı (ölçülmeyende null). */
  achieved?: boolean | null;
}

export interface StudentQuestionAnswerDto {
  questionNumber: number;
  givenAnswer: string;
  correctOptions: string;
  isCorrect: boolean;
  isEmpty: boolean;
  earnedPoints: number;
  maxPoints: number;
  isMultiMark?: boolean;
  isCancelled?: boolean;
  /** Classic question of a Mixed (or OpenEnded) exam; scored by hand, not on the optical form. */
  isOpenEnded?: boolean;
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
  multiMarkCount?: number;
}

export interface ExamAnalysisResponse {
  examId: number;
  offeringId: number;
  courseCode: string;
  courseName: string;
  academicYear: string;
  examType: ExamType;
  evaluationType?: EvaluationType;
  /** Not politikasından gelen sınav başarı eşiği (%). */
  passThreshold?: number;
  /** Öğrenme çıktısı başarı eşiği (%). */
  outcomeSuccessThreshold?: number;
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
  /** Dekanlık Paneli'nden başkan adayı olarak açıldı (rolü henüz verilmemiş olabilir). */
  isHeadCandidate: boolean;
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

/** Toplu giriş bilgisi: e-postayla mı gidecek, liste olarak mı indirilecek. */
export interface CredentialDeliveryDto {
  emailEnabled: boolean;
  validHours: number;
}

export type LoginCredentialStatus = 'Emailed' | 'InList' | 'Skipped';

export interface LoginCredentialResultDto {
  userId: number;
  fullName: string;
  email: string;
  status: LoginCredentialStatus;
  reason?: string | null;
  /** Only for "InList" rows, returned once. */
  temporaryPassword?: string | null;
  expiresAt?: string | null;
}

export interface SendLoginCredentialsResponse {
  emailEnabled: boolean;
  emailed: number;
  listed: number;
  skipped: number;
  results: LoginCredentialResultDto[];
}

/** Dekanlık: kurumsal hesabı düzenleme; kadro bölümü isteğe bağlıdır. */
export interface UpdateFacultyAccountRequest {
  personnelId: string;
  fullName: string;
  title?: string | null;
  email: string;
  homeDepartmentId: number | null;
}

/** Dekanlık: başkan adayına hesap açma; bölüm verilirse aynı işlemde bölüm başkanı atanır. */
export interface CreateHeadAccountRequest extends SaveUserRequest {
  headOfDepartmentId?: number | null;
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
  bolognaProgramId?: string | null;
  bolognaSyncedAt?: string | null;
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
  bolognaProgramId?: string | null;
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
  courseType?: CourseType | null;
  theoryHours?: number | null;
  practiceHours?: number | null;
  isActiveInCatalog?: boolean;
  latestOutcomeVersionNo?: number | null;
  latestOutcomeSource?: OutcomeSetSource | null;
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
  outcomeSetId?: number | null;
  outcomeSetVersionNo?: number | null;
  latestOutcomeSetVersionNo?: number | null;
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
  offeringId?: number | null;
  courseLabel?: string | null;
}

export interface AuditLogFilterOptionsDto {
  users: { id: number; label: string }[];
  courses: { id: number; label: string }[];
  scope: 'faculty' | 'department' | 'instructor';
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
  passThreshold?: number;
  outcomeSuccessThreshold?: number;
  version?: number;
  effectiveFromTermId?: number | null;
  updatedAt?: string | null;
}

export interface GradingRuleHistoryDto {
  version: number;
  changedAt: string;
  changedBy?: string | null;
  effectiveFromTermLabel?: string | null;
  appliedOfferingCount: number;
  midtermWeight: number;
  finalWeight: number;
  passThreshold: number;
  outcomeSuccessThreshold: number;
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

// ---------- Bologna aktarımı (alt proje 2) ----------

export type CourseType = 'Compulsory' | 'Elective';

export type OutcomeSetSource = 'Bologna' | 'Manual';

export type ImportBatchStatus = 'Fetching' | 'Ready' | 'Applied' | 'Discarded';

export type ImportChangeKind = 'New' | 'Changed' | 'Unchanged' | 'Removed';

export type ImportDetailStatus = 'Pending' | 'Fetched' | 'Failed' | 'NotApplicable';

export type ImportDecision = 'Pending' | 'Approved' | 'Rejected';

export interface BolognaImportSummaryDto {
  id: number;
  departmentId: number;
  status: ImportBatchStatus;
  startedAt: string;
  startedByFullName: string;
  totalItems: number;
  pendingDetails: number;
  failedDetails: number;
}

export interface FetchDetailsResultDto {
  fetched: number;
  failed: number;
  remaining: number;
  status: ImportBatchStatus;
}

export interface CourseFieldsDto {
  courseCode: string;
  courseName: string;
  semester?: number | null;
  ects?: number | null;
  courseType?: CourseType | null;
  theoryHours?: number | null;
  practiceHours?: number | null;
  isActiveInCatalog: boolean;
}

export interface BolognaImportItemDto {
  id: number;
  changeKind: ImportChangeKind;
  detailStatus: ImportDetailStatus;
  decision: ImportDecision;
  isBlocked: boolean;
  outcomesChanged: boolean;
  error?: string | null;
  warning?: string | null;
  matchedCourseId?: number | null;
  current?: CourseFieldsDto | null;
  incoming: CourseFieldsDto;
  currentOutcomes: string[];
  incomingOutcomes: string[];
  currentOutcomeVersionNo?: number | null;
}

export interface BolognaImportDetailDto {
  summary: BolognaImportSummaryDto;
  items: BolognaImportItemDto[];
}

export interface ItemDecisionRequest {
  itemId: number;
  decision: ImportDecision;
}

export interface ApplyImportResultDto {
  created: number;
  updated: number;
  deactivated: number;
  rejected: number;
  outcomeSetsCreated: number;
  draftOfferingsMoved: number;
}

export interface LearningOutcomeItemDto {
  id: number;
  code: string;
  orderNo: number;
  description: string;
}

export interface LearningOutcomeSetDto {
  id: number;
  courseId: number;
  versionNo: number;
  source: OutcomeSetSource;
  note?: string | null;
  createdAt: string;
  createdByFullName?: string | null;
  outcomes: LearningOutcomeItemDto[];
}

export interface CreateOutcomeSetRequest {
  outcomes: { code?: string | null; description: string }[];
  note: string;
}

export interface OfferingOutcomeSetDto {
  offeringId: number;
  outcomeSetId?: number | null;
  versionNo?: number | null;
  latestVersionNo?: number | null;
}

// ==================== BOLOGNA TERM SETUP ====================

export interface TermSetupCourseDto {
  bolognaCourseId: string;
  code: string;
  name: string;
  semester?: number | null;
  classYear?: number | null;
  ects?: number | null;
  courseType?: CourseType | null;
  coordinatorRawName?: string | null;
  instructorName?: string | null;
  matchedUserId?: number | null;
  matchedUserFullName?: string | null;
  existsInCatalog: boolean;
  alreadyOffered: boolean;
}

export interface TermSetupPreviewDto {
  term: { id: number; academicYear: string; season: TermSeason; status: TermStatus; label: string };
  courses: TermSetupCourseDto[];
}

export type TermSetupStatus = 'Created' | 'AlreadyOffered' | 'Failed';

export interface TermSetupResultItemDto {
  bolognaCourseId: string;
  code?: string | null;
  status: TermSetupStatus;
  offeringId?: number | null;
  responsibleFullName?: string | null;
  userCreated: boolean;
  error?: string | null;
  warning?: string | null;
  /** Bologna "Öğretim Elemanı" rows assigned to the new offering as assistants. */
  assistantFullNames?: string[];
}

export interface TermSetupResultDto {
  results: TermSetupResultItemDto[];
}
