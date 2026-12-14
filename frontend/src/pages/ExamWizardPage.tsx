import React, { useEffect, useState } from 'react';
import { HelpTip } from '../components/HelpTip';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { BookletMappingPanel } from '../components/BookletMappingPanel';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Activity,
  AlertCircle,
  Award,
  BarChart3,
  Check,
  ChevronDown,
  ChevronUp,
  Download,
  FileSpreadsheet,
  FileText,
  HelpCircle,
  Plus,
  RefreshCw,
  Search,
  Sparkles,
  TrendingUp,
  Upload,
  UserCheck,
  Users,
} from 'lucide-react';
import { AppLayout } from '../components/AppLayout';
import {
  adminApi,
  calculateTermScoreAndGrade,
  canAdvanceToStep,
  DEFAULT_LETTER_GRADE_RANGES,
  examsApi,
  extractErrorMessage,
  offeringsApi,
} from '../api/client';
import type { EvaluationType, ExamType, MatchType } from '../types';
import { OutcomeMappingStep } from '../components/OutcomeMappingStep';
import { examExtrasApi, type ScoreChangeDto } from '../api/examExtrasApi';
import {
  buildMappingPayload,
  clampMappings,
  mergeMappingState,
  toLinkState,
  type LinkState,
  type MappingState,
} from '../lib/outcomeMapping';
import { AiAnswerKeyImport } from '../components/ai/AiAnswerKeyImport';
import type { ParsedQuestionDto } from '../api/ai';
import { saveBlob } from '../lib/download';

const EXAM_TYPE_LABELS: Record<ExamType, string> = {
  Midterm: 'Vize',
  Final: 'Final',
  Makeup: 'Bütünleme',
};

const WIZARD_STEPS = [
  { step: 1, displayStep: 1, title: 'Dosya Yükleme' },
  { step: 2, displayStep: 2, title: 'Cevap Anahtarı' },
  { step: 3, displayStep: 3, title: 'Veri Eşleştirme' },
  { step: 4, displayStep: 4, title: 'Not Düzenleme' },
  { step: 5, displayStep: 5, title: 'Öğrenme Çıktıları' },
];

const OPEN_ENDED_WIZARD_STEPS = [
  { step: 1, displayStep: 1, title: 'Sınıf Listesi Yükleme' },
  { step: 4, displayStep: 2, title: 'Not Düzenleme' },
  { step: 5, displayStep: 3, title: 'Soru ve Çıktı Eşleme' },
];

const OPTIONS = ['A', 'B', 'C', 'D', 'E'];

export const ExamWizardPage: React.FC = () => {
  const { offeringId, examId } = useParams<{ offeringId: string; examId: string }>();
  const numericOfferingId = Number(offeringId);
  const numericExamId = Number(examId);
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  const [activeStep, setActiveStep] = useState<number>(1);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);
  // Kapalı dönemde not düzeltmesi için zorunlu gerekçe (backend: REASON_REQUIRED).
  const [correctionReason, setCorrectionReason] = useState('');

  // Step 1 states
  const [opticalFile, setOpticalFile] = useState<File | null>(null);
  const [classListFile, setClassListFile] = useState<File | null>(null);
  const [showFormatGuide, setShowFormatGuide] = useState<boolean>(false);

  // Step 2 states
  const [maxScore, setMaxScore] = useState<number>(100);
  const [questionCount, setQuestionCount] = useState<number>(25);
  const [bookletCount, setBookletCount] = useState<number>(1);
  const [answerKeyApproval, setAnswerKeyApproval] = useState<boolean>(false);
  const [activeBooklet, setActiveBooklet] = useState<string>('A');
  const [distributePointsDynamically, setDistributePointsDynamically] = useState<boolean>(true);
  const [allowMultipleCorrectOptions, setAllowMultipleCorrectOptions] = useState<boolean>(false);
  const [selectedOpticalRowId, setSelectedOpticalRowId] = useState<string>('');
  const [answersByBooklet, setAnswersByBooklet] = useState<
    Record<string, Record<number, { options: string[]; pointValue: number; cancelled?: boolean; openEnded?: boolean }>>
  >({ A: {} });

  // Step 3 states (Eşleşmeyenleri Seçip Eşleştirme)
  const [selectedUnmatchedOpticalId, setSelectedUnmatchedOpticalId] = useState<number | null>(null);
  const [selectedUnmatchedStudentId, setSelectedUnmatchedStudentId] = useState<number | null>(null);

  // Step 4 states
  const [scoreSearch, setScoreSearch] = useState<string>('');
  const [showBonusModal, setShowBonusModal] = useState<boolean>(false);
  const [bonusAmount, setBonusAmount] = useState<string>('5');
  const [manualAdjustments, setManualAdjustments] = useState<Record<number, number>>({});
  // Score history panel: null = whole exam, otherwise one student
  const [historyStudentId, setHistoryStudentId] = useState<number | null>(null);

  // Step 5 state: outcome id → question numbers (texts are read-only, from the offering's version)
  const [mappings, setMappings] = useState<MappingState>({});
  const [links, setLinks] = useState<LinkState>({});
  // Question texts from an AI-parsed question file; used as context for the outcome-mapping suggestion.
  const [questionTexts, setQuestionTexts] = useState<Record<number, string>>({});

  const { data: exam, isLoading: examLoading } = useQuery({
    queryKey: ['exam', numericExamId],
    queryFn: () => examsApi.get(numericExamId),
    enabled: Number.isFinite(numericExamId) && numericExamId > 0,
  });

  const { data: offering } = useQuery({
    queryKey: ['offering', numericOfferingId],
    queryFn: () => offeringsApi.get(numericOfferingId),
    enabled: Number.isFinite(numericOfferingId) && numericOfferingId > 0,
  });
  const isClosedTerm = offering?.termStatus === 'Closed';

  const { data: opticalPreview = [] } = useQuery({
    queryKey: ['exam-optical-preview', numericExamId],
    queryFn: () => examsApi.getOpticalPreview(numericExamId),
    enabled: Number.isFinite(numericExamId) && numericExamId > 0,
  });

  const { data: answerKeyData } = useQuery({
    queryKey: ['exam-answer-key', numericExamId],
    queryFn: () => examsApi.getAnswerKey(numericExamId),
    enabled: Number.isFinite(numericExamId) && numericExamId > 0,
  });

  const { data: matchingData, refetch: refetchMatching } = useQuery({
    queryKey: ['exam-matching', numericExamId],
    queryFn: () => examsApi.getMatching(numericExamId),
    enabled: Number.isFinite(numericExamId) && numericExamId > 0,
  });

  const { data: scoresData, refetch: refetchScores } = useQuery({
    queryKey: ['exam-scores', numericExamId],
    queryFn: () => examsApi.getScores(numericExamId),
    enabled: Number.isFinite(numericExamId) && numericExamId > 0,
  });

  const { data: scoreChanges = [] } = useQuery<ScoreChangeDto[]>({
    queryKey: ['exam-score-changes', numericExamId],
    queryFn: () => examExtrasApi.getScoreChanges(numericExamId),
    enabled: Number.isFinite(numericExamId) && numericExamId > 0,
  });

  const { data: savedOutcomes } = useQuery({
    queryKey: ['exam-outcomes', numericExamId],
    queryFn: () => examsApi.getLearningOutcomes(numericExamId),
    enabled: Number.isFinite(numericExamId) && numericExamId > 0,
  });

  const [evaluationTypeOverride, setEvaluationTypeOverride] = useState<EvaluationType | null>(
    () => {
      const stored = localStorage.getItem(`selcuk_sds_eval_type_${numericExamId}`);
      return stored === 'OpenEnded' || stored === 'MultipleChoice' || stored === 'Mixed' ? stored : null;
    }
  );

  useEffect(() => {
    const stored = localStorage.getItem(`selcuk_sds_eval_type_${numericExamId}`);
    if (stored === 'OpenEnded' || stored === 'MultipleChoice' || stored === 'Mixed') {
      setEvaluationTypeOverride(stored);
    } else if (exam?.evaluationType) {
      setEvaluationTypeOverride(exam.evaluationType);
    }
  }, [numericExamId, exam?.evaluationType]);

  const effectiveEvaluationType: EvaluationType =
    evaluationTypeOverride ?? exam?.evaluationType ?? 'MultipleChoice';
  const isOpenEnded = effectiveEvaluationType === 'OpenEnded';
  const isMixed = effectiveEvaluationType === 'Mixed';
  const visibleSteps = isOpenEnded ? OPEN_ENDED_WIZARD_STEPS : WIZARD_STEPS;

  const handleSwitchEvaluationType = async (nextType: EvaluationType) => {
    setErrorMsg(null);
    setEvaluationTypeOverride(nextType);
    localStorage.setItem(`selcuk_sds_eval_type_${numericExamId}`, nextType);
    if (nextType === 'OpenEnded' && (activeStep === 2 || activeStep === 3)) {
      setActiveStep((exam?.studentCount ?? 0) > 0 ? 4 : 1);
    }
    setSuccessMsg(
      nextType === 'OpenEnded'
        ? 'Sınav türü "Açık Uçlu (Klasik)" olarak değiştirildi.'
        : nextType === 'Mixed'
          ? 'Sınav türü "Karma (Test + Klasik)" olarak değiştirildi. Cevap anahtarında klasik soruları işaretleyin; puanları öğrenci listesindeki "Soru N" sütunlarına yazın.'
          : 'Sınav türü "Çoktan Seçmeli (Test)" olarak değiştirildi.'
    );
    try {
      const updated = await examsApi.updateEvaluationType(numericExamId, nextType);
      queryClient.setQueryData(['exam', numericExamId], updated);
      invalidateAll();
    } catch {
      // Yerel seçim korunur
    }
  };

  // Vize girilmişse ve şu an Final veya Bütünleme giriliyorsa Not Düzenleme adımında canlı Harf Notu gösterimi için sorgular
  const { data: courseExams = [] } = useQuery({
    queryKey: ['offering-exams', numericOfferingId],
    queryFn: () => offeringsApi.listExams(numericOfferingId),
    enabled: Number.isFinite(numericOfferingId) && numericOfferingId > 0,
  });

  const midtermExam = courseExams.find(
    (e) => e.examType === 'Midterm' && (e.isCompleted || e.studentCount > 0)
  );
  const finalExamForMakeup = courseExams.find(
    (e) => e.examType === 'Final' && (e.isCompleted || e.studentCount > 0)
  );

  const showLiveLetterGrade = Boolean(
    (exam?.examType === 'Final' || exam?.examType === 'Makeup') &&
      midtermExam &&
      midtermExam.id !== numericExamId
  );

  const { data: midtermScoresData } = useQuery({
    queryKey: ['exam-scores', midtermExam?.id],
    queryFn: () => examsApi.getScores(midtermExam!.id),
    enabled: showLiveLetterGrade && Boolean(midtermExam?.id),
  });

  const { data: finalScoresData } = useQuery({
    queryKey: ['exam-scores', finalExamForMakeup?.id],
    queryFn: () => examsApi.getScores(finalExamForMakeup!.id),
    enabled:
      showLiveLetterGrade &&
      exam?.examType === 'Makeup' &&
      Boolean(finalExamForMakeup?.id) &&
      finalExamForMakeup?.id !== numericExamId,
  });

  const { data: gradingRule } = useQuery({
    queryKey: ['grading-rules'],
    queryFn: () => adminApi.getGradingRules(),
    enabled: showLiveLetterGrade,
  });

  const midtermScoreByStudentNo = React.useMemo(() => {
    const map = new Map<string, number | null>();
    for (const st of midtermScoresData?.students ?? []) {
      map.set(st.studentNumber.trim().toUpperCase(), st.finalExamScore ?? st.rawScore ?? 0);
    }
    return map;
  }, [midtermScoresData]);

  const finalScoreByStudentNo = React.useMemo(() => {
    const map = new Map<string, number | null>();
    for (const st of finalScoresData?.students ?? []) {
      map.set(st.studentNumber.trim().toUpperCase(), st.finalExamScore ?? st.rawScore ?? 0);
    }
    return map;
  }, [finalScoresData]);

  // Açık uçlu sınavda 2. (Cevap Anahtarı) veya 3. (Veri Eşleştirme) adımda kalınırsa uygun adıma yönlendir
  useEffect(() => {
    if (isOpenEnded && (activeStep === 2 || activeStep === 3)) {
      setActiveStep((exam?.studentCount ?? 0) > 0 ? 4 : 1);
    }
  }, [isOpenEnded, activeStep, exam?.studentCount]);

  // Sync answer key state when loaded
  useEffect(() => {
    if (!answerKeyData) return;
    setMaxScore(answerKeyData.maxScore || 100);
    setQuestionCount(answerKeyData.questionCount || 25);
    setBookletCount(answerKeyData.bookletCount || 1);
    setAnswerKeyApproval(Boolean(answerKeyData.approved));
    setDistributePointsDynamically(answerKeyData.distributePointsDynamically);
    setAllowMultipleCorrectOptions(answerKeyData.allowMultipleCorrectOptions);

    const defaultPoint = Number(
      ((answerKeyData.maxScore || 100) / Math.max(1, answerKeyData.questionCount || 25)).toFixed(2)
    );
    const map: Record<string, Record<number, { options: string[]; pointValue: number; cancelled?: boolean; openEnded?: boolean }>> = {};
    const booklets = Array.from({ length: answerKeyData.bookletCount || 1 }, (_, i) =>
      String.fromCharCode(65 + i)
    );
    for (const b of booklets) {
      map[b] = {};
      for (let q = 1; q <= (answerKeyData.questionCount || 25); q++) {
        map[b][q] = { options: ['A'], pointValue: defaultPoint };
      }
    }
    for (const qItem of answerKeyData.questions) {
      const b = qItem.bookletType || 'A';
      if (!map[b]) map[b] = {};
      map[b][qItem.questionNumber] = {
        options: qItem.correctOptions
          ? qItem.correctOptions.split(',').map((s) => s.trim()).filter(Boolean)
          : ['A'],
        pointValue: qItem.pointValue,
        cancelled: Boolean(qItem.isCancelled),
        openEnded: Boolean(qItem.isOpenEnded),
      };
    }
    setAnswersByBooklet(map);
  }, [answerKeyData]);

  useEffect(() => {
    if (savedOutcomes) {
      setMappings((prev) => mergeMappingState(prev, savedOutcomes));
      setLinks((prev) => ({ ...toLinkState(savedOutcomes), ...prev }));
    }
  }, [savedOutcomes]);

  useEffect(() => {
    if (scoresData?.students) {
      const adj: Record<number, number> = {};
      for (const s of scoresData.students) {
        adj[s.id] = s.manualAdjustment ?? 0;
      }
      setManualAdjustments(adj);
    }
  }, [scoresData]);

  const invalidateAll = () => {
    queryClient.invalidateQueries({ queryKey: ['exam', numericExamId] });
    queryClient.invalidateQueries({ queryKey: ['exam-optical-preview', numericExamId] });
    queryClient.invalidateQueries({ queryKey: ['exam-answer-key', numericExamId] });
    queryClient.invalidateQueries({ queryKey: ['exam-matching', numericExamId] });
    queryClient.invalidateQueries({ queryKey: ['exam-scores', numericExamId] });
    queryClient.invalidateQueries({ queryKey: ['exam-score-changes', numericExamId] });
    queryClient.invalidateQueries({ queryKey: ['exam-outcomes', numericExamId] });
    queryClient.invalidateQueries({ queryKey: ['exam-analysis', numericExamId] });
    queryClient.invalidateQueries({ queryKey: ['offering-exams', numericOfferingId] });
    queryClient.invalidateQueries({ queryKey: ['offering', numericOfferingId] });
    queryClient.invalidateQueries({ queryKey: ['offerings'] });
    queryClient.invalidateQueries({ queryKey: ['term-evaluation', numericOfferingId] });
  };

  // Mutations
  const uploadMutation = useMutation({
    mutationFn: () =>
      examsApi.uploadFiles(numericExamId, {
        classListFile,
        opticalFile: isOpenEnded ? null : opticalFile,
      }),
    onSuccess: (res) => {
      setErrorMsg(null);
      if (res.detectedQuestionCount) {
        // Classic exam list with "Soru 1..N" columns: question count and per-question points come from the file.
        setQuestionCount(res.detectedQuestionCount);
        setMappings((prev) => clampMappings(prev, res.detectedQuestionCount!));
      }
      const detected = res.detectedQuestionCount
        ? isOpenEnded
          ? ` Listeden ${res.detectedQuestionCount} soru ve her öğrencinin soru bazlı puanları okundu.`
          : ` Optik dosyadan soru sayısı ${res.detectedQuestionCount} olarak algılandı.`
        : '';
      const warnings = res.warnings?.length ? ` Uyarı: ${res.warnings.join(' ')}` : '';
      setSuccessMsg(
        (isOpenEnded
          ? 'Sınıf listesi ve klasik sınav puanları başarıyla yüklendi.'
          : 'Dosyalar başarıyla yüklendi ve ayrıştırıldı.') + detected + warnings
      );
      invalidateAll();
      setActiveStep(isOpenEnded ? 4 : 2);
    },
    onError: (err) => setErrorMsg(extractErrorMessage(err)),
  });

  const saveAnswerKeyMutation = useMutation({
    mutationFn: () => {
      const booklets = Array.from({ length: bookletCount }, (_, i) =>
        String.fromCharCode(65 + i)
      );
      const dynamicPt = Number((maxScore / Math.max(1, questionCount)).toFixed(2));
      return examsApi.saveAnswerKey(numericExamId, {
        maxScore,
        questionCount,
        bookletCount,
        distributePointsDynamically,
        allowMultipleCorrectOptions,
        approve: answerKeyApproval,
        booklets: booklets.map((b) => ({
          bookletType: b,
          questions: Array.from({ length: questionCount }, (_, idx) => {
            const qNo = idx + 1;
            const entry = answersByBooklet[b]?.[qNo];
            const opts = entry?.options?.length ? entry.options.join(',') : 'A';
            return {
              questionNumber: qNo,
              correctOptions: opts,
              pointValue: distributePointsDynamically ? dynamicPt : entry?.pointValue ?? dynamicPt,
              isCancelled: Boolean(entry?.cancelled),
              isOpenEnded: isMixed && Boolean(answersByBooklet.A?.[qNo]?.openEnded),
            };
          }),
        })),
      });
    },
    onSuccess: (res) => {
      setErrorMsg(null);
      queryClient.invalidateQueries({ queryKey: ['booklet-mapping', numericExamId] });
      invalidateAll();
      if (res.bookletCount > 1 && !res.bookletMappingConfirmed) {
        setSuccessMsg('Cevap anahtarı kaydedildi ve onaylandı. Birden fazla kitapçık olduğu için aşağıdaki Kitapçık Eşleştirme bölümünü kontrol edip onaylayın.');
        return;
      }
      setSuccessMsg('Cevap anahtarı kaydedildi ve onaylandı.');
      setActiveStep(3);
    },
    onError: (err) => setErrorMsg(extractErrorMessage(err)),
  });

  const runMatchMutation = useMutation({
    mutationFn: () => examsApi.runMatch(numericExamId, false),
    onSuccess: () => {
      setErrorMsg(null);
      setSuccessMsg('Otomatik veri eşleştirme tamamlandı.');
      invalidateAll();
    },
    onError: (err) => setErrorMsg(extractErrorMessage(err)),
  });

  const manualMatchMutation = useMutation({
    mutationFn: (payload: { opticalRecordId: number; examStudentId: number | null }) =>
      examsApi.manualMatch(numericExamId, payload),
    onSuccess: () => {
      setErrorMsg(null);
      refetchMatching();
      invalidateAll();
    },
    onError: (err) => setErrorMsg(extractErrorMessage(err)),
  });

  const resetMatchMutation = useMutation({
    mutationFn: () => examsApi.resetMatches(numericExamId),
    onSuccess: () => {
      setErrorMsg(null);
      setSuccessMsg('Eşleştirmeler varsayılana sıfırlandı.');
      invalidateAll();
    },
    onError: (err) => setErrorMsg(extractErrorMessage(err)),
  });

  const confirmMatchesMutation = useMutation({
    mutationFn: (payload: { approveIds?: number[]; rejectIds?: number[]; approveAll?: boolean }) =>
      examExtrasApi.confirmMatches(numericExamId, payload),
    onSuccess: (_data, payload) => {
      setErrorMsg(null);
      setSuccessMsg(
        payload.rejectIds?.length
          ? 'Şüpheli eşleşme reddedildi; optik kayıt eşleşmeyenlere taşındı.'
          : 'Şüpheli eşleşme onaylandı ve puanlamaya dahil edildi.'
      );
      refetchMatching();
      invalidateAll();
    },
    onError: (err) => setErrorMsg(extractErrorMessage(err)),
  });

  const markAbsentMutation = useMutation({
    mutationFn: () => examsApi.markUnmatchedAbsent(numericExamId),
    onSuccess: () => {
      setErrorMsg(null);
      setSuccessMsg(
        'Eşleşmeyen sınıf listesi öğrencileri "Sınava Girmedi (-1)" olarak işaretlendi. Bu öğrenciler sınav istatistiklerini etkilemez.'
      );
      refetchMatching();
      refetchScores();
      invalidateAll();
    },
    onError: (err) => setErrorMsg(extractErrorMessage(err)),
  });

  const calculateScoresMutation = useMutation({
    mutationFn: () => examsApi.calculateScores(numericExamId),
    onSuccess: () => {
      setErrorMsg(null);
      refetchScores();
      invalidateAll();
    },
    onError: (err) => setErrorMsg(extractErrorMessage(err)),
  });

  const bonusMutation = useMutation({
    mutationFn: () =>
      examExtrasApi.applyBonus(numericExamId, {
        bonusScore: Number(bonusAmount) || 0,
        additive: false,
        reason: correctionReason.trim(),
      }),
    onSuccess: () => {
      setErrorMsg(null);
      setShowBonusModal(false);
      setSuccessMsg('Bonus puan tüm öğrencilere uygulandı.');
      refetchScores();
      invalidateAll();
    },
    onError: (err) => setErrorMsg(extractErrorMessage(err)),
  });

  const updateSingleScoreMutation = useMutation({
    mutationFn: ({ studentId, manualAdjustment }: { studentId: number; manualAdjustment: number }) =>
      examsApi.updateStudentScore(numericExamId, studentId, {
        manualAdjustment,
        reason: correctionReason.trim(),
      }),
    onSuccess: () => {
      setErrorMsg(null);
      refetchScores();
      invalidateAll();
    },
    onError: (err) => setErrorMsg(extractErrorMessage(err)),
  });

  const revertScoreMutation = useMutation({
    mutationFn: (studentId: number) =>
      examExtrasApi.revertLastScoreChange(numericExamId, studentId, correctionReason.trim()),
    onSuccess: () => {
      setErrorMsg(null);
      setSuccessMsg('Son not değişikliği geri alındı (geri alma da kayda geçti).');
      refetchScores();
      invalidateAll();
    },
    onError: (err) => setErrorMsg(extractErrorMessage(err)),
  });

  /** Every score change needs a reason (yönerge §3); returns false and shows a message when missing. */
  const requireReason = (): boolean => {
    if (correctionReason.trim().length > 0) return true;
    setErrorMsg('Not değişikliği için önce "Değişiklik gerekçesi" alanını doldurun.');
    return false;
  };

  const completeExamMutation = useMutation({
    mutationFn: () => examsApi.completeExam(numericExamId, buildMappingPayload(savedOutcomes ?? [], mappings, questionCount, links), questionCount),
    onSuccess: async (completedExam) => {
      queryClient.setQueryData(['exam', numericExamId], completedExam);
      queryClient.setQueryData<typeof completedExam[]>(
        ['offering-exams', numericOfferingId],
        (prev = []) => {
          const filtered = prev.filter(
            (e) => e.id !== completedExam.id && e.examType !== completedExam.examType
          );
          return [...filtered, completedExam];
        }
      );
      invalidateAll();
      await queryClient.invalidateQueries({ queryKey: ['offering-exams', numericOfferingId] });
      navigate(`/offerings/${numericOfferingId}/exams/${numericExamId}/analysis`);
    },
    onError: (err) => setErrorMsg(extractErrorMessage(err)),
  });

  const toggleQuestionOption = (qNo: number, opt: string) => {
    setAnswersByBooklet((prev) => {
      const bookletMap = { ...(prev[activeBooklet] || {}) };
      const current = bookletMap[qNo] || {
        options: ['A'],
        pointValue: Number((maxScore / Math.max(1, questionCount)).toFixed(2)),
      };
      let nextOpts: string[];
      if (allowMultipleCorrectOptions) {
        nextOpts = current.options.includes(opt)
          ? current.options.filter((o) => o !== opt)
          : [...current.options, opt].sort();
        if (nextOpts.length === 0) nextOpts = [opt];
      } else {
        nextOpts = [opt];
      }
      bookletMap[qNo] = { ...current, options: nextOpts };
      return { ...prev, [activeBooklet]: bookletMap };
    });
  };

  const toggleQuestionCancelled = (qNo: number) => {
    setAnswersByBooklet((prev) => {
      const bookletMap = { ...(prev[activeBooklet] || {}) };
      const current = bookletMap[qNo] || {
        options: ['A'],
        pointValue: Number((maxScore / Math.max(1, questionCount)).toFixed(2)),
      };
      bookletMap[qNo] = { ...current, cancelled: !current.cancelled };
      return { ...prev, [activeBooklet]: bookletMap };
    });
  };

  /** Karma sınav: soruyu klasik/test olarak işaretler (tüm kitapçıklarda aynı soru numarası). */
  const toggleQuestionOpenEnded = (qNo: number) => {
    setAnswersByBooklet((prev) => {
      const next = { ...prev };
      const target = !prev.A?.[qNo]?.openEnded;
      for (const b of Object.keys(next).length ? Object.keys(next) : ['A']) {
        const bookletMap = { ...(next[b] || {}) };
        const current = bookletMap[qNo] || {
          options: ['A'],
          pointValue: Number((maxScore / Math.max(1, questionCount)).toFixed(2)),
        };
        bookletMap[qNo] = { ...current, openEnded: target };
        next[b] = bookletMap;
      }
      return next;
    });
  };

  /** Writes a reviewed AI draft into the active booklet; unreadable questions keep their current value. */
  const handleApplyAiDraft = (questions: ParsedQuestionDto[]) => {
    const dynamicPt = Number((maxScore / Math.max(1, questionCount)).toFixed(2));
    setAnswersByBooklet((prev) => {
      const bookletMap = { ...(prev[activeBooklet] || {}) };
      for (const q of questions) {
        if (q.number < 1 || q.number > questionCount) continue;
        const options = (q.answer ?? '')
          .split(',')
          .map((s) => s.trim().toUpperCase())
          .filter((s) => OPTIONS.includes(s));
        if (q.unreadable || options.length === 0) continue;
        bookletMap[q.number] = {
          ...bookletMap[q.number],
          options: allowMultipleCorrectOptions ? options : [options[0]],
          pointValue: q.points ?? bookletMap[q.number]?.pointValue ?? dynamicPt,
        };
      }
      return { ...prev, [activeBooklet]: bookletMap };
    });
    setQuestionTexts(
      Object.fromEntries(questions.filter((q) => q.text).map((q) => [q.number, q.text as string]))
    );
  };

  const handleSelectOpticalForAnswerKey = (opticalIdStr: string) => {
    setSelectedOpticalRowId(opticalIdStr);
    const rec = opticalPreview.find((r) => String(r.id) === opticalIdStr);
    if (!rec) return;

    // Anahtar satırının uzunluğu soru sayısını belirler (fazladan soruların "A" ile dolup puanı düşürmemesi için).
    const keyLength = (rec.rawAnswers ?? '').trimEnd().length;
    const count = keyLength >= 1 && keyLength <= 200 ? keyLength : questionCount;
    if (count !== questionCount) {
      setQuestionCount(count);
      setMappings((prev) => clampMappings(prev, count));
      setSuccessMsg(`Seçilen anahtar satırında ${count} soru var; soru sayısı ${count} olarak güncellendi.`);
    }
    const dynamicPt = Number((maxScore / Math.max(1, count)).toFixed(2));
    setAnswersByBooklet((prev) => {
      const bookletMap = { ...(prev[activeBooklet] || {}) };
      for (let q = 1; q <= count; q++) {
        const ch = rec.rawAnswers?.[q - 1]?.toUpperCase();
        const validOpt = OPTIONS.includes(ch) ? ch : 'A';
        bookletMap[q] = {
          options: [validOpt],
          pointValue: bookletMap[q]?.pointValue ?? dynamicPt,
        };
      }
      return { ...prev, [activeBooklet]: bookletMap };
    });
  };

  const handleStepClick = (targetStep: number) => {
    setErrorMsg(null);
    setSuccessMsg(null);
    const allowed = canAdvanceToStep(targetStep, {
      currentStep: Math.max(exam?.currentStep ?? 1, activeStep),
      hasStudents: (exam?.studentCount ?? 0) > 0 || Boolean(classListFile),
      hasOptical: (exam?.opticalRecordCount ?? 0) > 0 || Boolean(opticalFile),
      hasAnswerKey: (exam?.questionKeyCount ?? 0) > 0,
      evaluationType: effectiveEvaluationType,
    });
    if (!allowed) {
      setErrorMsg('Bu adıma geçmeden önce önceki adımları tamamlamalısınız.');
      return;
    }
    if (!isOpenEnded && targetStep >= 4 && pendingMatches.length > 0) {
      setErrorMsg(
        `Onay bekleyen ${pendingMatches.length} şüpheli eşleşme var. Veri Eşleştirme adımında onaylayın veya reddedin.`
      );
      return;
    }
    setActiveStep(targetStep);
  };

  const examTypeName = exam ? EXAM_TYPE_LABELS[exam.examType] : 'Vize';

  const renderMatchBadge = (matchType: MatchType) => {
    switch (matchType) {
      case 'Exact':
        return (
          <span className="px-2.5 py-1 rounded-full text-xs font-semibold bg-emerald-50 text-emerald-700 border border-emerald-200">
            Tam Eşleşme (Exact)
          </span>
        );
      case 'Fuzzy':
        return (
          <span className="px-2.5 py-1 rounded-full text-xs font-semibold bg-amber-50 text-amber-700 border border-amber-200">
            Esnek Eşleşme (Onaylı)
          </span>
        );
      case 'FuzzyPending':
        return (
          <span className="px-2.5 py-1 rounded-full text-xs font-semibold bg-orange-100 text-orange-800 border border-orange-300">
            Onay bekliyor
          </span>
        );
      case 'Manual':
        return (
          <span className="px-2.5 py-1 rounded-full text-xs font-semibold bg-blue-50 text-blue-700 border border-blue-200">
            Manuel Eşleşme
          </span>
        );
      default:
        return (
          <span className="px-2.5 py-1 rounded-full text-xs font-semibold bg-red-50 text-red-700 border border-red-200">
            Eşleşmedi
          </span>
        );
    }
  };

  const allOpticalRecords = matchingData?.opticalRecords ?? [];
  const allClassStudents = matchingData?.students ?? [];

  // Answer-key rows are never student rows: excluded from manual matching and unmatched counts.
  const answerKeyRows = allOpticalRecords.filter((rec) => rec.isAnswerKeyRow);
  const unmatchedOpticals = allOpticalRecords.filter(
    (rec) => !rec.isAnswerKeyRow && (!rec.matchedExamStudentId || rec.matchType === 'Unmatched')
  );
  const pendingMatches = allOpticalRecords.filter(
    (rec) => rec.matchType === 'FuzzyPending' && Boolean(rec.matchedExamStudentId)
  );
  const matchedOpticals = allOpticalRecords.filter(
    (rec) => Boolean(rec.matchedExamStudentId) && rec.matchType !== 'Unmatched'
  );

  const matchedStudentIdSet = new Set<number>(
    matchedOpticals.map((rec) => rec.matchedExamStudentId!).filter(Boolean)
  );
  const unmatchedStudents = allClassStudents.filter((st) => !matchedStudentIdSet.has(st.id));
  const absentMarkedStudents = unmatchedStudents.filter(
    (st) => st.rawScore === -1 || st.finalExamScore === -1
  );

  useEffect(() => {
    if (unmatchedOpticals.length === 0) {
      setSelectedUnmatchedOpticalId(null);
    } else if (
      selectedUnmatchedOpticalId === null ||
      !unmatchedOpticals.some((r) => r.id === selectedUnmatchedOpticalId)
    ) {
      setSelectedUnmatchedOpticalId(unmatchedOpticals[0].id);
    }

    if (unmatchedStudents.length === 0) {
      setSelectedUnmatchedStudentId(null);
    } else if (
      selectedUnmatchedStudentId === null ||
      !unmatchedStudents.some((s) => s.id === selectedUnmatchedStudentId)
    ) {
      setSelectedUnmatchedStudentId(unmatchedStudents[0].id);
    }
  }, [matchingData, unmatchedOpticals.length, unmatchedStudents.length]);

  const filteredScoreStudents = (scoresData?.students ?? []).filter((s) => {
    if (!scoreSearch.trim()) return true;
    const q = scoreSearch.toLowerCase();
    return (
      s.studentNumber.toLowerCase().includes(q) || s.fullName.toLowerCase().includes(q)
    );
  });

  // Not Düzenleme sayfasının altında canlı gösterilecek istatistikler (-1 Sınava Girmedi hariç)
  const liveScoreStats = React.useMemo(() => {
    const allStudents = scoresData?.students ?? [];
    const totalStudents = allStudents.length;
    const validScores: number[] = [];

    for (const st of allStudents) {
      const isAbsent = st.rawScore === -1 || st.finalExamScore === -1;
      if (isAbsent) continue;
      const adjVal = manualAdjustments[st.id] ?? st.manualAdjustment ?? 0;
      const score = Math.min(
        maxScore,
        Math.max(
          0,
          Math.round(
            ((st.rawScore ?? 0) + (st.projectScore ?? 0) + (st.bonusScore ?? 0) + adjVal) * 100
          ) / 100
        )
      );
      validScores.push(score);
    }

    validScores.sort((a, b) => a - b);
    const participatedCount = validScores.length;

    if (participatedCount === 0) {
      return {
        totalStudents,
        participatedCount: 0,
        averageScore: 0,
        successRate: 0,
        medianScore: 0,
        stdDev: 0,
        minScore: 0,
        maxScoreAchieved: 0,
      };
    }

    const sum = validScores.reduce((acc, v) => acc + v, 0);
    const averageScore = sum / participatedCount;
    const passThreshold = maxScore * 0.5;
    const passedCount = validScores.filter((v) => v >= passThreshold).length;
    const successRate = (passedCount * 100) / participatedCount;
    const mid = Math.floor(participatedCount / 2);
    const medianScore =
      participatedCount % 2 === 1
        ? validScores[mid]
        : (validScores[mid - 1] + validScores[mid]) / 2;

    let stdDev = 0;
    if (participatedCount > 1) {
      const varianceSum = validScores.reduce((acc, v) => acc + Math.pow(v - averageScore, 2), 0);
      stdDev = Math.sqrt(varianceSum / (participatedCount - 1));
    }

    return {
      totalStudents,
      participatedCount,
      averageScore,
      successRate,
      medianScore,
      stdDev,
      minScore: validScores[0],
      maxScoreAchieved: validScores[participatedCount - 1],
    };
  }, [scoresData?.students, manualAdjustments, maxScore]);

  return (
    <AppLayout
      breadcrumbs={[
        { label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' },
        { label: exam?.courseName || 'Veri Yapıları ve Algoritmalar', to: `/offerings/${numericOfferingId}` },
        { label: examTypeName, to: `/offerings/${numericOfferingId}` },
        { label: 'Yeni Sınav Girişi' },
      ]}
    >
      {examLoading ? (
        <div className="bg-white rounded-2xl border border-gray-100 p-12 text-center text-sm text-gray-500">
          Sınav bilgileri yükleniyor...
        </div>
      ) : (
        <div className="max-w-5xl mx-auto space-y-6">
          {/* Test / Klasik Sınav Türü Geçiş Çubuğu ve Stepper Header */}
          <div className="bg-white rounded-2xl shadow-sm border border-gray-100 px-6 py-5 space-y-5">
            <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3 pb-4 border-b border-gray-100">
              <div>
                <span className="text-xs font-bold text-gray-800">Sınav Değerlendirme Türü</span>
                <p className="text-[11px] text-gray-500">
                  İstediğiniz zaman Çoktan Seçmeli (Test), Açık Uçlu (Klasik) ve Karma (test + klasik soru) sınav türleri arasında geçiş yapabilirsiniz.
                </p>
              </div>
              <div className="inline-flex rounded-xl bg-gray-100 p-1 gap-1 self-start sm:self-auto">
                <button
                  type="button"
                  onClick={() => handleSwitchEvaluationType('MultipleChoice')}
                  className={`px-3.5 py-1.5 rounded-lg text-xs font-semibold transition-all cursor-pointer ${
                    effectiveEvaluationType === 'MultipleChoice'
                      ? 'bg-[#F5C518] text-gray-900 shadow-2xs'
                      : 'text-gray-600 hover:text-gray-900'
                  }`}
                >
                  Çoktan Seçmeli (Test)
                </button>
                <button
                  type="button"
                  onClick={() => handleSwitchEvaluationType('OpenEnded')}
                  className={`px-3.5 py-1.5 rounded-lg text-xs font-semibold transition-all cursor-pointer ${
                    isOpenEnded
                      ? 'bg-[#F5C518] text-gray-900 shadow-2xs'
                      : 'text-gray-600 hover:text-gray-900'
                  }`}
                >
                  Açık Uçlu (Klasik)
                </button>
                <button
                  type="button"
                  onClick={() => handleSwitchEvaluationType('Mixed')}
                  className={`px-3.5 py-1.5 rounded-lg text-xs font-semibold transition-all cursor-pointer ${
                    isMixed
                      ? 'bg-[#F5C518] text-gray-900 shadow-2xs'
                      : 'text-gray-600 hover:text-gray-900'
                  }`}
                >
                  Karma (Test + Klasik)
                </button>
              </div>
            </div>

            <div className="flex items-center justify-between">
              {visibleSteps.map((item, idx) => {
                const isCurrent = activeStep === item.step;
                const isCompleted = activeStep > item.step || (exam?.currentStep ?? 1) > item.step;
                return (
                  <React.Fragment key={item.step}>
                    <button
                      type="button"
                      onClick={() => handleStepClick(item.step)}
                      className="flex flex-col items-center gap-2 group focus:outline-none"
                    >
                      <div
                        className={`w-9 h-9 rounded-full flex items-center justify-center text-xs font-bold transition-all ${
                          isCurrent
                            ? 'bg-[#F5C518] text-gray-900 ring-4 ring-[#F5C518]/25'
                            : isCompleted
                            ? 'bg-emerald-500 text-white'
                            : 'bg-gray-100 text-gray-400'
                        }`}
                      >
                        {isCompleted && !isCurrent ? <Check className="w-4 h-4" /> : item.displayStep}
                      </div>
                      <span
                        className={`text-xs font-medium ${
                          isCurrent
                            ? 'text-gray-900 font-semibold'
                            : isCompleted
                            ? 'text-emerald-700'
                            : 'text-gray-400'
                        }`}
                      >
                        {item.title}
                      </span>
                    </button>
                    {idx < visibleSteps.length - 1 && (
                      <div
                        className={`flex-1 h-0.5 mx-3 rounded ${
                          activeStep > item.step ? 'bg-emerald-400' : 'bg-gray-200'
                        }`}
                      />
                    )}
                  </React.Fragment>
                );
              })}
            </div>
          </div>

          {(isClosedTerm || activeStep === 4) && (
            <div className="bg-amber-50 border border-amber-200 rounded-xl px-4 py-3 text-sm text-amber-900 space-y-2">
              <p className="font-semibold">
                {isClosedTerm
                  ? 'Dönem kapalı: not düzeltmeleri gerekçeyle birlikte denetim kaydına yazılır.'
                  : 'Her not değişikliği (manuel düzeltme, bonus, toplu düzenleme, geri alma) eski/yeni değer, kullanıcı, tarih ve gerekçeyle kaydedilir.'}
              </p>
              <label className="block text-xs font-semibold" htmlFor="correction-reason">
                Değişiklik gerekçesi (zorunlu)
              </label>
              <textarea
                id="correction-reason"
                value={correctionReason}
                onChange={(e) => setCorrectionReason(e.target.value)}
                maxLength={1000}
                rows={2}
                placeholder="Örn: Maddi hata düzeltmesi — itiraz dilekçesi no. 12"
                className="w-full rounded-lg border border-amber-200 bg-white px-3 py-2 text-xs text-gray-900 focus:outline-none focus:ring-2 focus:ring-[#F5C518]"
              />
            </div>
          )}

          {errorMsg && (
            <div className="bg-red-50 border border-red-200 text-red-700 rounded-xl px-4 py-3 text-sm flex items-center gap-2">
              <AlertCircle className="w-4 h-4 shrink-0" />
              <span>{errorMsg}</span>
            </div>
          )}

          {successMsg && (
            <div className="bg-emerald-50 border border-emerald-200 text-emerald-700 rounded-xl px-4 py-3 text-sm flex items-center gap-2">
              <Check className="w-4 h-4 shrink-0" />
              <span>{successMsg}</span>
            </div>
          )}

          {/* STEP 1: DOSYA YÜKLEME */}
          {activeStep === 1 && (
            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-8 space-y-6">
              <div>
                <h2 className="text-lg font-bold text-gray-900 flex items-center gap-2">
                  {isOpenEnded
                    ? 'Sınıf Listesi ve Klasik Sınav Puanlarını Yükleyin'
                    : 'Dosyaları Yükleyin'}
                  <HelpTip text="Çoktan seçmeli sınavda optik okuyucu çıktısını (.txt) ve sınıf listesini (.xlsx) yükleyin. Açık uçlu sınavda her öğrencinin soru soru puanlarını içeren Excel listesini yükleyin. Karma sınavda klasik sorular sınıf listesindeki “Soru N” sütunlarından okunur." />
                </h2>
                <p className="text-xs text-gray-500 mt-1">
                  {isOpenEnded
                    ? 'Öğrenci numarası, ad soyad, her sorudan alınan puan (Soru 1, Soru 2, …) ve toplam puanı içeren tek bir Excel (.xlsx) listesi yükleyin. Soru sayısı ve soru bazlı puanlar listeden otomatik okunur.'
                    : isMixed
                      ? 'Karma sınav: test soruları için optik okuyucu çıktısını (.txt), klasik sorular için her klasik sorunun puanını "Soru N" sütununda içeren sınıf listesini (.xlsx) yükleyin. Hangi soruların klasik olduğunu cevap anahtarı adımında işaretlersiniz.'
                      : 'Optik okuyucu çıktısını (.txt) ve öğrenci sınıf listesini (.xlsx) yükleyin.'}
                </p>
              </div>

              <div className={`grid grid-cols-1 ${isOpenEnded ? '' : 'md:grid-cols-2'} gap-5`}>
                {/* Optik Dosyası (Sadece Çoktan Seçmeli Sınavda Gösterilir) */}
                {!isOpenEnded && (
                  <label className="border-2 border-dashed border-gray-200 hover:border-[#F5C518] rounded-2xl p-6 flex flex-col items-center justify-center text-center cursor-pointer transition-colors bg-gray-50/40">
                    <FileText className="w-10 h-10 text-[#F5C518] mb-3" />
                    <span className="text-sm font-semibold text-gray-900">Optik Dosyası (.txt)</span>
                    <span className="text-xs text-gray-500 mt-1">
                      {opticalFile
                        ? opticalFile.name
                        : exam?.opticalRecordCount
                        ? `Mevcut: ${exam.opticalRecordCount} optik satır yüklü`
                        : 'Dosya seçmek için tıklayın'}
                    </span>
                    <input
                      type="file"
                      accept=".txt"
                      className="hidden"
                      onChange={(e) => setOpticalFile(e.target.files?.[0] ?? null)}
                    />
                  </label>
                )}

                {/* Sınıf Listesi */}
                <label className="border-2 border-dashed border-gray-200 hover:border-[#F5C518] rounded-2xl p-6 flex flex-col items-center justify-center text-center cursor-pointer transition-colors bg-gray-50/40">
                  <FileSpreadsheet className="w-10 h-10 text-emerald-600 mb-3" />
                  <span className="text-sm font-semibold text-gray-900">
                    {isOpenEnded
                      ? 'Sınıf Listesi ve Klasik Sınav Puanları (.xlsx)'
                      : isMixed
                        ? 'Sınıf Listesi + Klasik Soru Puanları (.xlsx)'
                        : 'Sınıf Listesi (.xlsx)'}
                  </span>
                  <span className="text-xs text-gray-500 mt-1">
                    {classListFile
                      ? classListFile.name
                      : exam?.studentCount
                      ? `Mevcut: ${exam.studentCount} öğrenci yüklü`
                      : 'Excel dosyası (.xlsx) seçmek için tıklayın'}
                  </span>
                  <input
                    type="file"
                    accept=".xlsx,.xls"
                    className="hidden"
                    onChange={(e) => setClassListFile(e.target.files?.[0] ?? null)}
                  />
                </label>
              </div>

              <div className="bg-amber-50 border border-amber-200 rounded-xl p-4 text-xs text-amber-900">
                {isOpenEnded ? (
                  <>
                    <strong>Not:</strong> Açık uçlu (klasik) sınavlarda optik form veya öğrenci eşleştirme işlemi yapılmaz. Excel listesinde{' '}
                    <strong>Öğrenci No</strong>, <strong>Ad Soyad</strong>, <strong>Soru 1…Soru N</strong> ve <strong>Toplam</strong> sütunları bulunur;
                    soru sayısı ve her öğrencinin hangi sorudan kaç puan aldığı otomatik atanır. Sınava girmeyen öğrencinin Toplam hücresine{' '}
                    <strong>-1</strong> yazınız.
                  </>
                ) : (
                  <>
                    <strong>Not:</strong> Sistemden aldığınız öğrenci listesini doğrudan yükleyebilirsiniz.
                    Başlık satırları otomatik algılanır.
                  </>
                )}
              </div>

              {/* Format Rehberi Accordion */}
              <div className="border border-gray-200 rounded-xl overflow-hidden">
                <button
                  type="button"
                  onClick={() => setShowFormatGuide((v) => !v)}
                  className="w-full px-4 py-3 bg-gray-50 hover:bg-gray-100 flex items-center justify-between text-xs font-semibold text-gray-700"
                >
                  <span className="flex items-center gap-2">
                    <HelpCircle className="w-4 h-4 text-[#F5C518]" />
                    {isOpenEnded
                      ? 'Klasik Sınav Sınıf Listesi Formatı Nasıl Olmalı?'
                      : 'Sınıf Listesi Formatı Nasıl Olmalı?'}
                  </span>
                  {showFormatGuide ? (
                    <ChevronUp className="w-4 h-4" />
                  ) : (
                    <ChevronDown className="w-4 h-4" />
                  )}
                </button>
                {showFormatGuide && (
                  <div className="p-4 text-xs text-gray-600 space-y-2 bg-white">
                    {isOpenEnded ? (
                      <>
                        <p>
                          İlk satır başlık olmalı: <strong>Öğrenci No</strong>, <strong>Ad Soyad</strong>, her soru için
                          bir sütun (<strong>Soru 1</strong>, <strong>Soru 2</strong>, …) ve en sonda{' '}
                          <strong>Toplam</strong>. Soru sütunlarından soru sayısı ve her öğrencinin soru bazlı puanı
                          otomatik okunur; soru sütunu yoksa yalnızca <strong>Puan</strong>/<strong>Toplam</strong>{' '}
                          sütunu da yeterlidir. Sınava girmeyen öğrencinin Toplam hücresine <strong>-1</strong> yazılır.
                        </p>
                        <table className="w-full border border-gray-200 text-left text-xs">
                          <thead className="bg-gray-50">
                            <tr>
                              {['Öğrenci No', 'Ad Soyad', 'Soru 1', 'Soru 2', 'Soru 3', 'Soru 4', 'Soru 5', 'Toplam'].map((h) => (
                                <th key={h} className="border border-gray-200 px-2 py-1.5">
                                  {h}
                                </th>
                              ))}
                            </tr>
                          </thead>
                          <tbody>
                            {[
                              ['20210001', 'AHMET YILMAZ', '18', '15', '20', '12', '20', '85'],
                              ['20210002', 'AYŞE KAYA', '20', '10', '14', '16', '10', '70'],
                              ['20210003', 'MEHMET DEMİR', '', '', '', '', '', '-1 (Girmedi)'],
                            ].map((row) => (
                              <tr key={row[0]}>
                                {row.map((cell, i) => (
                                  <td
                                    key={i}
                                    className={`border border-gray-200 px-2 py-1 ${i === row.length - 1 ? 'font-semibold' : ''}`}
                                  >
                                    {cell}
                                  </td>
                                ))}
                              </tr>
                            ))}
                          </tbody>
                        </table>
                        <p className="text-gray-500">
                          Puanlama yüzdesi için sorular eşit ağırlıklı kabul edilir (ör. 100 puanlık 5 soruda her soru 20
                          puan). Toplam sütunu soru puanlarının toplamıyla uyuşmazsa soru puanları esas alınır ve uyarı
                          gösterilir.
                        </p>
                      </>
                    ) : (
                      <>
                        <p>
                          Excel dosyasında <strong>Öğrenci No</strong> ve <strong>Ad Soyad</strong>{' '}
                          sütunlarının bulunması yeterlidir:
                        </p>
                        <table className="w-full border border-gray-200 text-left text-xs">
                          <thead className="bg-gray-50">
                            <tr>
                              <th className="border border-gray-200 px-3 py-1.5">Öğrenci No</th>
                              <th className="border border-gray-200 px-3 py-1.5">Ad Soyad</th>
                            </tr>
                          </thead>
                          <tbody>
                            <tr>
                              <td className="border border-gray-200 px-3 py-1">20210001</td>
                              <td className="border border-gray-200 px-3 py-1">AHMET YILMAZ</td>
                            </tr>
                            <tr>
                              <td className="border border-gray-200 px-3 py-1">20210002</td>
                              <td className="border border-gray-200 px-3 py-1">AYŞE KAYA</td>
                            </tr>
                          </tbody>
                        </table>
                        <p className="pt-1">
                          <strong>Optik dosya işaretleri:</strong> boşluk = <strong>boş</strong> cevap; A–E = işaretlenen
                          şık; <strong>*</strong> veya başka bir karakter = <strong>çift / geçersiz işaret</strong> (yanlış
                          sayılır). Öğrenci numarası sıfırlardan oluşan ve adı boş satırlar <strong>cevap anahtarı
                          satırı</strong> kabul edilir ve öğrenci eşleştirmesine katılmaz.
                        </p>
                      </>
                    )}
                  </div>
                )}
              </div>

              <div className="flex justify-end gap-3 pt-2">
                {exam && exam.studentCount > 0 && (
                  <button
                    type="button"
                    onClick={() => setActiveStep(isOpenEnded ? 4 : 2)}
                    className="px-5 py-2.5 rounded-xl border border-gray-200 text-sm font-semibold text-gray-700 hover:bg-gray-50"
                  >
                    Mevcut Dosyalarla Devam Et
                  </button>
                )}
                <button
                  type="button"
                  disabled={
                    uploadMutation.isPending ||
                    (isOpenEnded ? !classListFile : !opticalFile && !classListFile)
                  }
                  onClick={() => uploadMutation.mutate()}
                  className="bg-[#F5C518] hover:bg-[#E0B10F] disabled:opacity-50 text-gray-900 font-semibold px-6 py-2.5 rounded-xl text-sm flex items-center gap-2"
                >
                  <Upload className="w-4 h-4" />
                  {uploadMutation.isPending ? 'Yükleniyor...' : 'Yükle ve Devam Et'}
                </button>
              </div>
            </div>
          )}

          {/* STEP 2: CEVAP ANAHTARI */}
          {activeStep === 2 && (
            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-8 space-y-6">
              <div>
                <h2 className="text-lg font-bold text-gray-900 flex items-center gap-2">Cevap Anahtarı
                  <HelpTip text="Anahtarı optikteki anahtar satırından, yapay zekâ ile soru kitapçığından veya elle oluşturun. Anahtarı kontrol edip onay kutusunu işaretlemeden devam edilmez; birden çok kitapçık varsa kitapçık eşleştirmesini de onaylayın." />
                </h2>
                <p className="text-xs text-gray-500 mt-1">
                  Maksimum puanı, kitapçık sayısını ve her sorunun doğru şıkkını belirleyin.
                </p>
              </div>

              <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
                <div>
                  <label className="block text-xs font-semibold text-gray-700 mb-1">
                    Maksimum Puan
                  </label>
                  <input
                    type="number"
                    min={1}
                    max={1000}
                    value={maxScore}
                    onChange={(e) => setMaxScore(Number(e.target.value) || 100)}
                    className="w-full px-3.5 py-2 rounded-xl border border-gray-200 text-sm"
                  />
                </div>
                <div>
                  <label className="block text-xs font-semibold text-gray-700 mb-1">
                    Soru Sayısı
                  </label>
                  <input
                    type="number"
                    min={1}
                    max={200}
                    value={questionCount}
                    onChange={(e) => setQuestionCount(Number(e.target.value) || 25)}
                    className="w-full px-3.5 py-2 rounded-xl border border-gray-200 text-sm"
                  />
                </div>
                <div>
                  <label className="block text-xs font-semibold text-gray-700 mb-1">
                    Kitapçık Sayısı
                  </label>
                  <select
                    value={bookletCount}
                    onChange={(e) => {
                      const cnt = Number(e.target.value);
                      setBookletCount(cnt);
                      setActiveBooklet('A');
                    }}
                    className="w-full px-3.5 py-2 rounded-xl border border-gray-200 text-sm bg-white"
                  >
                    <option value={1}>1 (A)</option>
                    <option value={2}>2 (A, B)</option>
                    <option value={3}>3 (A, B, C)</option>
                    <option value={4}>4 (A, B, C, D)</option>
                  </select>
                </div>
              </div>

              <div className="flex flex-wrap gap-6 pt-1">
                <label className="flex items-center gap-2 text-xs font-medium text-gray-700 cursor-pointer">
                  <input
                    type="checkbox"
                    checked={distributePointsDynamically}
                    onChange={(e) => setDistributePointsDynamically(e.target.checked)}
                    className="rounded border-gray-300 text-[#F5C518] focus:ring-[#F5C518]"
                  />
                  Puanları Dinamik Dağıt (Her soru:{' '}
                  {(maxScore / Math.max(1, questionCount)).toFixed(2)} puan)
                </label>

                <label className="flex items-center gap-2 text-xs font-medium text-gray-700 cursor-pointer">
                  <input
                    type="checkbox"
                    checked={allowMultipleCorrectOptions}
                    onChange={(e) => setAllowMultipleCorrectOptions(e.target.checked)}
                    className="rounded border-gray-300 text-[#F5C518] focus:ring-[#F5C518]"
                  />
                  Birden fazla şıkkı doğru kabul et (ör. A,C — işaretlenen her doğru şık tam puan alır)
                </label>
              </div>

              {/* Optikten Seç Kutusu */}
              <div className="bg-amber-50/70 border border-[#F5C518]/60 rounded-xl p-4 flex flex-col sm:flex-row sm:items-center justify-between gap-3">
                <div className="flex items-center gap-2 text-xs font-semibold text-gray-900">
                  <Sparkles className="w-4 h-4 text-[#F5C518]" />
                  <span>Optikten seç (Cevap anahtarı satırını optik dosyadan otomatik doldur):</span>
                </div>
                <select
                  value={selectedOpticalRowId}
                  onChange={(e) => handleSelectOpticalForAnswerKey(e.target.value)}
                  className="px-3 py-1.5 rounded-lg border border-gray-200 text-xs bg-white min-w-[260px]"
                >
                  <option value="">-- Optik satırı seçin --</option>
                  {[...opticalPreview]
                    .sort((a, b) => Number(Boolean(b.isAnswerKeyRow)) - Number(Boolean(a.isAnswerKeyRow)))
                    .map((row) => (
                      <option key={row.id} value={String(row.id)}>
                        {row.isAnswerKeyRow ? `Anahtar satırı (${row.bookletType}) · ` : ''}Satır {row.lineNumber}:{' '}
                        {row.parsedStudentNumber || 'No Yok'} - {row.parsedName || 'İsimsiz'} ({row.bookletType})
                      </option>
                    ))}
                </select>
              </div>

              <AiAnswerKeyImport examId={numericExamId} onApply={handleApplyAiDraft} />

              {/* Kitapçık Sekmeleri */}
              {bookletCount > 1 && (
                <div className="flex gap-2">
                  {Array.from({ length: bookletCount }, (_, i) =>
                    String.fromCharCode(65 + i)
                  ).map((b) => (
                    <button
                      key={b}
                      type="button"
                      onClick={() => setActiveBooklet(b)}
                      className={`px-4 py-1.5 rounded-lg text-xs font-bold ${
                        activeBooklet === b
                          ? 'bg-[#F5C518] text-gray-900'
                          : 'bg-gray-100 text-gray-600'
                      }`}
                    >
                      {b} Kitapçığı
                    </button>
                  ))}
                </div>
              )}

              {/* Sorular Listesi */}
              <div>
                <h3 className="text-sm font-bold text-gray-800 mb-3">
                  Sorular ({questionCount})
                </h3>
                <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3 max-h-[420px] overflow-y-auto pr-1">
                  {Array.from({ length: questionCount }, (_, idx) => {
                    const qNo = idx + 1;
                    const selectedOpts = answersByBooklet[activeBooklet]?.[qNo]?.options ?? ['A'];
                    const isCancelled = Boolean(answersByBooklet[activeBooklet]?.[qNo]?.cancelled);
                    const isClassicQ = isMixed && Boolean(answersByBooklet.A?.[qNo]?.openEnded);
                    const ptVal = distributePointsDynamically
                      ? Number((maxScore / Math.max(1, questionCount)).toFixed(2))
                      : answersByBooklet[activeBooklet]?.[qNo]?.pointValue ??
                        Number((maxScore / Math.max(1, questionCount)).toFixed(2));
                    return (
                      <div
                        key={qNo}
                        className={`border rounded-xl p-3 flex items-center justify-between ${
                          isCancelled ? 'border-red-200 bg-red-50/50' : 'border-gray-200 bg-gray-50/40'
                        }`}
                      >
                        <div>
                          <span className="text-xs font-bold text-gray-900">Soru {qNo}</span>
                          <span className="block text-[11px] text-gray-500">{ptVal} Puan</span>
                          <button
                            type="button"
                            aria-pressed={isCancelled}
                            onClick={() => toggleQuestionCancelled(qNo)}
                            className={`mt-1 px-1.5 py-0.5 rounded text-[10px] font-bold border ${
                              isCancelled
                                ? 'bg-red-600 text-white border-red-600'
                                : 'bg-white text-gray-500 border-gray-200 hover:bg-gray-100'
                            }`}
                            title="İptal edilen soruda herkese tam puan verilir; soru madde analizine girmez."
                          >
                            {isCancelled ? 'İPTAL · herkese tam puan' : 'İptal et'}
                          </button>
                          {isMixed && (
                            <button
                              type="button"
                              aria-pressed={isClassicQ}
                              onClick={() => toggleQuestionOpenEnded(qNo)}
                              className={`mt-1 ml-1 px-1.5 py-0.5 rounded text-[10px] font-bold border ${
                                isClassicQ
                                  ? 'bg-blue-600 text-white border-blue-600'
                                  : 'bg-white text-gray-500 border-gray-200 hover:bg-gray-100'
                              }`}
                              title='Klasik soru: puanı öğrenci listesindeki "Soru N" sütunundan alınır (tüm kitapçıklarda aynı numara).'
                            >
                              {isClassicQ ? 'KLASİK' : 'Klasik yap'}
                            </button>
                          )}
                        </div>
                        <div className="flex items-center gap-1">
                          {isClassicQ ? (
                            <span className="text-[11px] text-blue-700 font-semibold max-w-[120px] text-right">
                              Puan listeden: "Soru {qNo}" sütunu
                            </span>
                          ) : OPTIONS.map((opt) => {
                            const active = selectedOpts.includes(opt);
                            return (
                              <button
                                key={opt}
                                type="button"
                                onClick={() => toggleQuestionOption(qNo, opt)}
                                className={`w-7 h-7 rounded-lg text-xs font-bold transition-colors ${
                                  active
                                    ? 'bg-[#F5C518] text-gray-900 shadow-sm'
                                    : 'bg-white border border-gray-200 text-gray-600 hover:bg-gray-100'
                                }`}
                              >
                                {opt}
                              </button>
                            );
                          })}
                        </div>
                      </div>
                    );
                  })}
                </div>
              </div>

              {answerKeyData && answerKeyData.bookletCount > 1 && answerKeyData.questions.length > 0 && (
                <BookletMappingPanel
                  examId={numericExamId}
                  canEdit
                  onConfirmed={() => {
                    invalidateAll();
                    setActiveStep(3);
                  }}
                />
              )}

              <div className="rounded-xl border border-gray-200 bg-gray-50 px-4 py-3 space-y-1">
                <label className="flex items-start gap-2 text-sm font-semibold text-gray-900">
                  <input
                    type="checkbox"
                    className="mt-1"
                    checked={answerKeyApproval}
                    onChange={(e) => setAnswerKeyApproval(e.target.checked)}
                  />
                  Yukarıdaki cevap anahtarını {bookletCount > 1 ? 'tüm kitapçıklar için ' : ''}soru soru kontrol ettim, doğru olduğunu onaylıyorum.
                </label>
                <p className="text-[11px] text-gray-500 pl-6">
                  Anahtar yapay zekâ ile soru dosyasından, optik dosyadaki anahtar satırından veya elle oluşturulmuş olabilir. Hangi yöntem
                  kullanılırsa kullanılsın, onaylanmadan puanlama ve değerlendirme başlatılamaz. Anahtar her değiştirildiğinde yeniden onay gerekir.
                  {answerKeyData?.approved && answerKeyData.approvedAt
                    ? ` Son onay: ${new Date(answerKeyData.approvedAt).toLocaleString('tr-TR')}.`
                    : ''}
                </p>
              </div>

              <div className="flex justify-between pt-2">
                <button
                  type="button"
                  onClick={() => setActiveStep(1)}
                  className="px-5 py-2.5 rounded-xl border border-gray-200 text-sm font-semibold text-gray-700 hover:bg-gray-50"
                >
                  Geri
                </button>
                <button
                  type="button"
                  disabled={saveAnswerKeyMutation.isPending || !answerKeyApproval}
                  title={!answerKeyApproval ? 'Önce cevap anahtarını kontrol edip onay kutusunu işaretleyin.' : undefined}
                  onClick={() => saveAnswerKeyMutation.mutate()}
                  className="bg-[#F5C518] hover:bg-[#E0B10F] text-gray-900 font-semibold px-6 py-2.5 rounded-xl text-sm disabled:opacity-50"
                >
                  {saveAnswerKeyMutation.isPending
                    ? 'Kaydediliyor...'
                    : 'Cevap Anahtarını Onayla, Kaydet ve Devam Et'}
                </button>
              </div>
            </div>
          )}

          {/* STEP 3: VERİ EŞLEŞTİRME */}
          {activeStep === 3 && (
            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-8 space-y-6">
              <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4">
                <div>
                  <h2 className="text-lg font-bold text-gray-900 flex items-center gap-2">Veri Eşleştirme
                    <HelpTip text="Optik formlar sınıf listesiyle öğrenci numarasına göre eşleşir. Eşleşmeyen kayıtları elle eşleştirin; sınava girmeyenleri “Girmedi” olarak işaretleyin." />
                  </h2>
                  <p className="text-xs text-gray-500 mt-1">
                    Önce yukarıdaki eşleşmeyen optik ve sınıf listesi kayıtlarını eşleştirin; kalan öğrencileri tek tıkla "Sınava Girmedi (-1)" olarak işaretleyin.
                  </p>
                </div>
                <div className="flex items-center gap-2">
                  <button
                    type="button"
                    onClick={() => runMatchMutation.mutate()}
                    className="px-3.5 py-2 rounded-xl bg-gray-100 hover:bg-gray-200 text-xs font-semibold text-gray-800 flex items-center gap-1.5"
                  >
                    <RefreshCw className="w-3.5 h-3.5" />
                    Otomatik Eşleştir
                  </button>
                  <button
                    type="button"
                    onClick={() => resetMatchMutation.mutate()}
                    className="px-3.5 py-2 rounded-xl border border-gray-200 hover:bg-gray-50 text-xs font-semibold text-gray-600"
                  >
                    Sıfırla
                  </button>
                </div>
              </div>

              {/* Özet Kartlar */}
              <div className="grid grid-cols-2 sm:grid-cols-5 gap-3">
                <div className="bg-emerald-50 border border-emerald-100 rounded-xl p-3">
                  <span className="text-[11px] text-emerald-700 font-semibold">Tam Eşleşme</span>
                  <p className="text-xl font-bold text-emerald-900">
                    {matchingData?.exactMatchCount ?? 0}
                  </p>
                </div>
                <div className="bg-amber-50 border border-amber-100 rounded-xl p-3">
                  <span className="text-[11px] text-amber-700 font-semibold">
                    Esnek Eşleşme (Onaylı / Bekleyen)
                  </span>
                  <p className="text-xl font-bold text-amber-900">
                    {matchingData?.fuzzyMatchCount ?? 0}
                    <span className="text-sm font-semibold text-orange-700"> / {pendingMatches.length}</span>
                  </p>
                </div>
                <div className="bg-blue-50 border border-blue-100 rounded-xl p-3">
                  <span className="text-[11px] text-blue-700 font-semibold">Manuel Eşleşme</span>
                  <p className="text-xl font-bold text-blue-900">
                    {matchingData?.manualMatchCount ?? 0}
                  </p>
                </div>
                <div className="bg-red-50 border border-red-100 rounded-xl p-3">
                  <span className="text-[11px] text-red-700 font-semibold">Eşleşmeyen Optik</span>
                  <p className="text-xl font-bold text-red-900">
                    {unmatchedOpticals.length}
                  </p>
                </div>
                <div className="bg-gray-100 border border-gray-200 rounded-xl p-3">
                  <span className="text-[11px] text-gray-700 font-semibold">
                    Boşta Kalan Öğrenci
                  </span>
                  <p className="text-xl font-bold text-gray-900">
                    {unmatchedStudents.length}
                    {absentMarkedStudents.length > 0 && (
                      <span className="ml-1.5 text-xs font-semibold text-gray-500">
                        ({absentMarkedStudents.length} girmedi)
                      </span>
                    )}
                  </p>
                </div>
              </div>

              {pendingMatches.length > 0 && (
                <div className="rounded-2xl border-2 border-orange-300 bg-orange-50/60 p-5 space-y-3">
                  <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
                    <div>
                      <h3 className="text-sm font-bold text-gray-900">
                        Şüpheli Eşleşmeler – Onay Bekliyor ({pendingMatches.length})
                      </h3>
                      <p className="text-xs text-gray-600 mt-1">
                        Numarası veya adı tam tutmayan optik kayıtlar kullanıcı onayı olmadan birleştirilmez. Onaylanana
                        kadar bu kayıtlar puanlamaya girmez; puan hesaplama ve sınavı tamamlama engellenir.
                      </p>
                    </div>
                    <button
                      type="button"
                      disabled={confirmMatchesMutation.isPending}
                      onClick={() => confirmMatchesMutation.mutate({ approveAll: true })}
                      className="px-4 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-700 disabled:opacity-50 text-xs font-bold text-white shrink-0"
                    >
                      Tümünü onayla
                    </button>
                  </div>
                  <div className="overflow-x-auto bg-white border border-orange-200 rounded-xl">
                    <table className="w-full text-left text-xs">
                      <thead className="bg-orange-50 text-gray-600">
                        <tr>
                          <th className="px-3 py-2">Optik Satır</th>
                          <th className="px-3 py-2">Optikte Okunan</th>
                          <th className="px-3 py-2">Önerilen Öğrenci</th>
                          <th className="px-3 py-2 text-right">İşlem</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-orange-100">
                        {pendingMatches.map((rec) => (
                          <tr key={rec.id}>
                            <td className="px-3 py-2 text-gray-500">#{rec.lineNumber}</td>
                            <td className="px-3 py-2">
                              <span className="font-mono font-semibold">{rec.parsedStudentNumber || '-'}</span>{' '}
                              <span className="text-gray-700">{rec.parsedName || '-'}</span>
                            </td>
                            <td className="px-3 py-2">
                              <span className="font-mono font-semibold">{rec.matchedStudentNumber}</span>{' '}
                              <span className="text-gray-700">{rec.matchedStudentName}</span>
                            </td>
                            <td className="px-3 py-2 text-right whitespace-nowrap">
                              <button
                                type="button"
                                disabled={confirmMatchesMutation.isPending}
                                onClick={() => confirmMatchesMutation.mutate({ approveIds: [rec.id] })}
                                className="px-3 py-1 rounded-lg bg-emerald-50 border border-emerald-200 text-emerald-700 font-semibold mr-1.5"
                              >
                                Onayla
                              </button>
                              <button
                                type="button"
                                disabled={confirmMatchesMutation.isPending}
                                onClick={() => confirmMatchesMutation.mutate({ rejectIds: [rec.id] })}
                                className="px-3 py-1 rounded-lg bg-red-50 border border-red-200 text-red-700 font-semibold"
                              >
                                Reddet
                              </button>
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                </div>
              )}

              {answerKeyRows.length > 0 && (
                <p className="text-[11px] text-gray-500">
                  {answerKeyRows.length} optik satır cevap anahtarı satırı olarak tanındı (öğrenci numarası sıfır, ad boş) ve
                  eşleştirmeye dahil edilmedi.
                </p>
              )}

              {/* ÜSTTE EŞLEŞMEYENLER PANELİ (Optik Listesi vs Sınıf Listesi) */}
              <div className="rounded-2xl border-2 border-amber-200 bg-amber-50/30 p-5 space-y-4">
                <div className="flex flex-col lg:flex-row lg:items-center justify-between gap-3">
                  <div>
                    <div className="flex items-center gap-2">
                      <span className="inline-flex items-center justify-center w-6 h-6 rounded-full bg-amber-500 text-white text-xs font-bold">
                        !
                      </span>
                      <h3 className="text-sm font-bold text-gray-900">
                        Eşleşmeyen Kayıtlar (Öncelikli Eşleştirme Alanı)
                      </h3>
                    </div>
                    <p className="text-xs text-gray-600 mt-1">
                      Soldan eşleşmeyen bir optik kaydı, sağdan ise sınıf listesindeki karşılığını seçip{' '}
                      <strong>"Seçilenleri Eşleştir"</strong> butonuna basın. Eşleşmeyen öğrencileri{' '}
                      <strong>"Kalan Öğrenciler Sınava Girmedi (-1)"</strong> butonuyla işaretleyebilirsiniz.
                    </p>
                  </div>

                  <div className="flex flex-wrap items-center gap-2.5 shrink-0">
                    <button
                      type="button"
                      disabled={
                        selectedUnmatchedOpticalId === null ||
                        selectedUnmatchedStudentId === null ||
                        manualMatchMutation.isPending
                      }
                      onClick={() => {
                        if (
                          selectedUnmatchedOpticalId !== null &&
                          selectedUnmatchedStudentId !== null
                        ) {
                          manualMatchMutation.mutate({
                            opticalRecordId: selectedUnmatchedOpticalId,
                            examStudentId: selectedUnmatchedStudentId,
                          });
                        }
                      }}
                      className="px-4 py-2.5 rounded-xl bg-[#F5C518] hover:bg-[#E0B10F] disabled:opacity-50 disabled:cursor-not-allowed text-xs font-bold text-gray-900 flex items-center gap-1.5 shadow-sm transition-all"
                    >
                      <Check className="w-4 h-4" />
                      {manualMatchMutation.isPending ? 'Eşleştiriliyor...' : 'Seçilenleri Eşleştir'}
                    </button>

                    <button
                      type="button"
                      disabled={unmatchedStudents.length === 0 || markAbsentMutation.isPending}
                      onClick={() => markAbsentMutation.mutate()}
                      className="px-4 py-2.5 rounded-xl bg-gray-900 hover:bg-gray-800 disabled:opacity-50 disabled:cursor-not-allowed text-xs font-semibold text-white flex items-center gap-1.5 shadow-sm transition-all"
                    >
                      {markAbsentMutation.isPending
                        ? 'İşaretleniyor...'
                        : `Kalan Öğrenciler Sınava Girmedi (${unmatchedStudents.length})`}
                    </button>
                  </div>
                </div>

                <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
                  {/* SOL SÜTUN: OPTİK LİSTEDE EŞLEŞMEYENLER */}
                  <div className="bg-white rounded-xl border border-gray-200 p-4 flex flex-col">
                    <div className="flex items-center justify-between pb-3 mb-3 border-b border-gray-100">
                      <div>
                        <h4 className="text-xs font-bold text-gray-900 uppercase tracking-wide">
                          Optik Listede Eşleşmeyenler
                        </h4>
                        <p className="text-[11px] text-gray-500 mt-0.5">
                          Optikte okunan öğrenci numarası ve ad soyad alt alta gösterilir
                        </p>
                      </div>
                      <span className="px-2.5 py-1 rounded-full text-xs font-bold bg-red-50 text-red-700 border border-red-200">
                        {unmatchedOpticals.length} Kayıt
                      </span>
                    </div>

                    {unmatchedOpticals.length === 0 ? (
                      <div className="py-8 text-center text-xs text-emerald-700 bg-emerald-50/60 rounded-xl border border-emerald-100 font-medium">
                        Tüm optik formlar sınıf listesindeki öğrencilerle eşleştirildi.
                      </div>
                    ) : (
                      <div className="space-y-2 max-h-80 overflow-y-auto pr-1">
                        {unmatchedOpticals.map((rec) => {
                          const isSelected = selectedUnmatchedOpticalId === rec.id;
                          return (
                            <button
                              key={rec.id}
                              type="button"
                              onClick={() => setSelectedUnmatchedOpticalId(rec.id)}
                              className={`w-full text-left p-3.5 rounded-xl border transition-all flex items-start justify-between gap-3 ${
                                isSelected
                                  ? 'border-[#F5C518] bg-amber-50/70 ring-2 ring-[#F5C518]/50 shadow-sm'
                                  : 'border-gray-200 hover:border-gray-300 hover:bg-gray-50/70 bg-white'
                              }`}
                            >
                              <div className="space-y-1 min-w-0">
                                <div className="flex items-center gap-2">
                                  <span className="px-2 py-0.5 rounded bg-gray-100 text-gray-600 text-[10px] font-semibold">
                                    Optik Satır #{rec.lineNumber}
                                  </span>
                                  <span className="px-2 py-0.5 rounded bg-amber-100/70 text-amber-800 text-[10px] font-semibold">
                                    Kitapçık {rec.bookletType || 'A'}
                                  </span>
                                </div>
                                <div className="text-xs text-gray-600 pt-0.5">
                                  <span className="text-gray-400 font-medium">Öğrenci No: </span>
                                  <span className="font-mono font-bold text-gray-900">
                                    {rec.parsedStudentNumber || '(Boş / Okunamadı)'}
                                  </span>
                                </div>
                                <div className="text-xs text-gray-600">
                                  <span className="text-gray-400 font-medium">Ad Soyad: </span>
                                  <span className="font-semibold text-gray-900">
                                    {rec.parsedName || '(Boş / Okunamadı)'}
                                  </span>
                                </div>
                              </div>
                              <div
                                className={`w-5 h-5 rounded-full border flex items-center justify-center shrink-0 mt-1 ${
                                  isSelected
                                    ? 'border-gray-900 bg-[#F5C518] text-gray-900'
                                    : 'border-gray-300 bg-white'
                                }`}
                              >
                                {isSelected && <Check className="w-3 h-3 stroke-[3]" />}
                              </div>
                            </button>
                          );
                        })}
                      </div>
                    )}
                  </div>

                  {/* SAĞ SÜTUN: SINIF LİSTESİNDE BOŞTA KALAN / EŞLEŞMEYEN ÖĞRENCİLER */}
                  <div className="bg-white rounded-xl border border-gray-200 p-4 flex flex-col">
                    <div className="flex items-center justify-between pb-3 mb-3 border-b border-gray-100">
                      <div>
                        <h4 className="text-xs font-bold text-gray-900 uppercase tracking-wide">
                          Sınıf Listesinden Eşleşmeyen Öğrenciler
                        </h4>
                        <p className="text-[11px] text-gray-500 mt-0.5">
                          Herhangi bir optik formla eşleşmemiş boşta kalan tüm öğrenciler
                        </p>
                      </div>
                      <span className="px-2.5 py-1 rounded-full text-xs font-bold bg-gray-100 text-gray-800 border border-gray-200">
                        {unmatchedStudents.length} Öğrenci
                      </span>
                    </div>

                    {unmatchedStudents.length === 0 ? (
                      <div className="py-8 text-center text-xs text-emerald-700 bg-emerald-50/60 rounded-xl border border-emerald-100 font-medium">
                        Sınıf listesindeki tüm öğrenciler optik kayıtlarla eşleştirildi.
                      </div>
                    ) : (
                      <div className="space-y-2 max-h-80 overflow-y-auto pr-1">
                        {unmatchedStudents.map((st) => {
                          const isSelected = selectedUnmatchedStudentId === st.id;
                          const isMarkedAbsent =
                            st.rawScore === -1 || st.finalExamScore === -1;
                          return (
                            <button
                              key={st.id}
                              type="button"
                              onClick={() => setSelectedUnmatchedStudentId(st.id)}
                              className={`w-full text-left p-3.5 rounded-xl border transition-all flex items-start justify-between gap-3 ${
                                isSelected
                                  ? 'border-[#F5C518] bg-amber-50/70 ring-2 ring-[#F5C518]/50 shadow-sm'
                                  : isMarkedAbsent
                                  ? 'border-gray-200 bg-gray-50/80 hover:bg-gray-100/70'
                                  : 'border-gray-200 hover:border-gray-300 hover:bg-gray-50/70 bg-white'
                              }`}
                            >
                              <div className="space-y-1 min-w-0">
                                <div className="flex items-center gap-2 flex-wrap">
                                  <div className="text-xs text-gray-600">
                                    <span className="text-gray-400 font-medium">Öğrenci No: </span>
                                    <span className="font-mono font-bold text-gray-900">
                                      {st.studentNumber}
                                    </span>
                                  </div>
                                  {isMarkedAbsent && (
                                    <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-gray-200 text-gray-800">
                                      Sınava Girmedi (-1)
                                    </span>
                                  )}
                                </div>
                                <div className="text-xs text-gray-600">
                                  <span className="text-gray-400 font-medium">Ad Soyad: </span>
                                  <span className="font-semibold text-gray-900">{st.fullName}</span>
                                </div>
                              </div>
                              <div
                                className={`w-5 h-5 rounded-full border flex items-center justify-center shrink-0 mt-1 ${
                                  isSelected
                                    ? 'border-gray-900 bg-[#F5C518] text-gray-900'
                                    : 'border-gray-300 bg-white'
                                }`}
                              >
                                {isSelected && <Check className="w-3 h-3 stroke-[3]" />}
                              </div>
                            </button>
                          );
                        })}
                      </div>
                    )}
                  </div>
                </div>
              </div>

              {/* ALTTA: EŞLEŞEN OPTİK KAYITLAR LİSTESİ */}
              <div className="space-y-2.5">
                <div className="flex items-center justify-between">
                  <h3 className="text-sm font-bold text-gray-900">
                    Eşleşen Kayıtlar ({matchedOpticals.length} / {allOpticalRecords.length})
                  </h3>
                  <span className="text-xs text-gray-500">
                    Eşleşmeyi değiştirmek veya kaldırmak için sağdaki seçim kutusunu kullanabilirsiniz.
                  </span>
                </div>

                <div className="overflow-x-auto border border-gray-100 rounded-xl">
                  <table className="w-full text-left text-xs">
                    <thead className="bg-gray-50 text-gray-600 uppercase">
                      <tr>
                        <th className="px-4 py-3">#</th>
                        <th className="px-4 py-3">Optik Öğrenci No</th>
                        <th className="px-4 py-3">Optik Ad Soyad</th>
                        <th className="px-4 py-3">Durum</th>
                        <th className="px-4 py-3">Eşleşen Sınıf Listesi Öğrencisi</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-gray-100">
                      {matchedOpticals.length === 0 ? (
                        <tr>
                          <td colSpan={5} className="px-4 py-6 text-center text-xs text-gray-400">
                            Henüz eşleşmiş optik kayıt bulunmuyor.
                          </td>
                        </tr>
                      ) : (
                        matchedOpticals.map((rec) => (
                          <tr key={rec.id} className="hover:bg-gray-50/60">
                            <td className="px-4 py-3 font-medium text-gray-500">{rec.lineNumber}</td>
                            <td className="px-4 py-3 font-mono font-semibold text-gray-900">
                              {rec.parsedStudentNumber || '-'}
                            </td>
                            <td className="px-4 py-3 text-gray-800">{rec.parsedName || '-'}</td>
                            <td className="px-4 py-3">{renderMatchBadge(rec.matchType)}</td>
                            <td className="px-4 py-3">
                              <select
                                value={rec.matchedExamStudentId ?? ''}
                                onChange={(e) => {
                                  const val = e.target.value ? Number(e.target.value) : null;
                                  manualMatchMutation.mutate({
                                    opticalRecordId: rec.id,
                                    examStudentId: val,
                                  });
                                }}
                                className="w-full px-2.5 py-1.5 rounded-lg border border-gray-200 text-xs bg-white"
                              >
                                <option value="">-- Eşleşmeyi Kaldır --</option>
                                {allClassStudents.map((st) => (
                                  <option key={st.id} value={st.id}>
                                    {st.studentNumber} - {st.fullName}
                                  </option>
                                ))}
                              </select>
                            </td>
                          </tr>
                        ))
                      )}
                    </tbody>
                  </table>
                </div>
              </div>

              <div className="flex justify-between pt-2">
                <button
                  type="button"
                  onClick={() => setActiveStep(2)}
                  className="px-5 py-2.5 rounded-xl border border-gray-200 text-sm font-semibold text-gray-700 hover:bg-gray-50"
                >
                  Geri
                </button>
                <button
                  type="button"
                  disabled={pendingMatches.length > 0 || calculateScoresMutation.isPending}
                  title={pendingMatches.length > 0 ? 'Önce şüpheli eşleşmeleri onaylayın veya reddedin.' : undefined}
                  onClick={async () => {
                    try {
                      await calculateScoresMutation.mutateAsync();
                      setActiveStep(4);
                    } catch {
                      // error message is shown by the mutation
                    }
                  }}
                  className="bg-[#F5C518] hover:bg-[#E0B10F] disabled:opacity-50 disabled:cursor-not-allowed text-gray-900 font-semibold px-6 py-2.5 rounded-xl text-sm"
                >
                  {pendingMatches.length > 0
                    ? `Önce ${pendingMatches.length} şüpheli eşleşmeyi onaylayın`
                    : 'Puanları Hesapla ve Devam Et'}
                </button>
              </div>
            </div>
          )}

          {/* STEP 4: NOT DÜZENLEME */}
          {activeStep === 4 && (
            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-8 space-y-6">
              <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4">
                <div>
                  <h2 className="text-lg font-bold text-gray-900 flex items-center gap-2">Not Düzenleme
                    <HelpTip text="Hesaplanan puanları kontrol edin. Bir puanı düzeltmek için gerekçe yazın; her değişiklik eski ve yeni değeriyle kaydedilir. Proje, quiz ve bonus puanları Değerlendirme Planı’nda girilir." />
                  </h2>
                  <p className="text-xs text-gray-500 mt-1">
                    Öğrencilerin ham puanlarını inceleyin ve gerekirse gerekçeli manuel düzeltme yapın. Proje, ödev, kısa sınav ve bonus bu sınavın puanına eklenmez; dersin Değerlendirme Planı'nda ilgili sınav grubunun içinde grup içi ağırlıkla veya ayrı bonus olarak tanımlanır. Sınava girmeyen (-1) öğrenciler istatistiklere dahil edilmez.
                  </p>
                </div>
                <div className="flex items-center flex-wrap gap-2.5">
                  <button
                    type="button"
                    onClick={async () => {
                      try {
                        const blob = await examsApi.exportExcel(numericExamId);
                        saveBlob(blob, `${exam?.courseCode || 'Ders'}_${exam?.examType || 'Sinav'}_Sinav_Basarisi_Analiz_ve_Degerlendirme_Formu.xlsx`);
                      } catch (err) {
                        setErrorMsg(extractErrorMessage(err, 'Excel dosyası indirilemedi.'));
                      }
                    }}
                    className="px-4 py-2 rounded-xl border border-gray-200 bg-white hover:bg-gray-50 text-xs font-semibold text-gray-800 cursor-pointer flex items-center gap-1.5"
                  >
                    <Download className="w-4 h-4 text-blue-600" />
                    Excel İndir
                  </button>
                  <Link
                    to={`/offerings/${numericOfferingId}/term-evaluation`}
                    className="px-4 py-2 rounded-xl bg-[#F5C518] hover:bg-[#E0B10F] text-xs font-semibold text-gray-900 flex items-center gap-1.5"
                    title="Proje, ödev, kısa sınav ve bonus dersin Değerlendirme Planı'nda tanımlanır ve girilir."
                  >
                    <Plus className="w-4 h-4" />
                    Proje / Quiz / Bonus → Değerlendirme Planı
                  </Link>
                </div>
              </div>

              {/* Arama Çubuğu */}
              <div className="relative">
                <Search className="w-4 h-4 text-gray-400 absolute left-3.5 top-1/2 -translate-y-1/2" />
                <input
                  type="text"
                  value={scoreSearch}
                  onChange={(e) => setScoreSearch(e.target.value)}
                  placeholder="Öğrenci numarası veya ad soyad ile ara..."
                  className="w-full pl-10 pr-4 py-2.5 rounded-xl border border-gray-200 text-xs"
                />
              </div>

              {/* Öğrenci Tablosu */}
              <div className="overflow-x-auto border border-gray-100 rounded-xl">
                <table className="w-full text-left text-xs">
                  <thead className="bg-gray-50 text-gray-600 uppercase">
                    <tr>
                      <th className="px-4 py-3">Öğrenci No</th>
                      <th className="px-4 py-3">Ad Soyad</th>
                      <th className="px-4 py-3">Ham Puan</th>
                      <th className="px-4 py-3">Manuel Düzeltme</th>
                      <th className="px-4 py-3">Düzeltilmiş Puan</th>
                      <th className="px-4 py-3">Geçmiş</th>
                      {showLiveLetterGrade && (
                        <th className="px-4 py-3">
                          Harf Notu ({exam?.examType === 'Makeup' ? 'Vize + Bütünleme' : 'Vize + Final'})
                        </th>
                      )}
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-gray-100">
                    {filteredScoreStudents.map((st) => {
                      const adjVal = manualAdjustments[st.id] ?? st.manualAdjustment ?? 0;
                      const isAbsent = st.rawScore === -1 || st.finalExamScore === -1;
                      const liveAdjustedScore = isAbsent
                        ? -1
                        : Math.min(
                            maxScore,
                            Math.max(
                              0,
                              Math.round(
                                ((st.rawScore ?? 0) +
                                  (st.projectScore ?? 0) +
                                  (st.bonusScore ?? 0) +
                                  adjVal) *
                                  100
                              ) / 100
                            )
                          );

                      const normalizedNo = st.studentNumber.trim().toUpperCase();
                      const midtermScore = midtermScoreByStudentNo.get(normalizedNo) ?? null;
                      const existingFinalScore = finalScoreByStudentNo.get(normalizedNo) ?? null;
                      const liveTermResult = showLiveLetterGrade
                        ? calculateTermScoreAndGrade(
                            midtermScore,
                            exam?.examType === 'Final' ? liveAdjustedScore : existingFinalScore,
                            exam?.examType === 'Makeup' ? liveAdjustedScore : null,
                            gradingRule?.midtermWeight ?? 40,
                            gradingRule?.finalWeight ?? 60,
                            gradingRule?.letterGradeRanges?.length
                              ? gradingRule.letterGradeRanges
                              : DEFAULT_LETTER_GRADE_RANGES
                          )
                        : null;

                      return (
                        <tr
                          key={st.id}
                          className={
                            isAbsent ? 'bg-gray-50/80 text-gray-500' : 'hover:bg-gray-50/60'
                          }
                        >
                          <td className="px-4 py-3 font-mono font-semibold text-gray-900">
                            {st.studentNumber}
                          </td>
                          <td className="px-4 py-3 font-medium text-gray-800">{st.fullName}</td>
                          <td className="px-4 py-3 font-semibold text-gray-700">
                            {isAbsent ? (
                              <span className="px-2 py-0.5 rounded-full text-[11px] font-bold bg-gray-200 text-gray-700">
                                -1 (Sınava Girmedi)
                              </span>
                            ) : (
                              st.rawScore ?? 0
                            )}
                          </td>
                          <td className="px-4 py-3">
                            {isAbsent ? (
                              <span className="text-[11px] text-gray-400 italic">
                                Sınava girmediği için ekleme uygulanmaz
                              </span>
                            ) : (
                              <div className="flex items-center gap-2">
                                {(st.projectScore || st.bonusScore) ? (
                                  <span className="text-gray-500" title="Eski sürümden kalan proje/bonus eklemesi">
                                    P:{st.projectScore} / B:{st.bonusScore} /
                                  </span>
                                ) : null}
                                <span className="text-gray-500">M:</span>
                                <input
                                  type="number"
                                  value={adjVal}
                                  onChange={(e) => {
                                    const next = Number(e.target.value) || 0;
                                    setManualAdjustments((prev) => ({ ...prev, [st.id]: next }));
                                  }}
                                  onBlur={() => {
                                    if (adjVal === (st.manualAdjustment ?? 0)) return;
                                    if (!requireReason()) {
                                      setManualAdjustments((prev) => ({ ...prev, [st.id]: st.manualAdjustment ?? 0 }));
                                      return;
                                    }
                                    updateSingleScoreMutation.mutate({
                                      studentId: st.id,
                                      manualAdjustment: adjVal,
                                    });
                                  }}
                                  className="w-16 px-2 py-1 rounded border border-gray-200 text-xs"
                                />
                              </div>
                            )}
                          </td>
                          <td className="px-4 py-3 font-bold text-gray-900">
                            {isAbsent ? (
                              <span className="font-mono text-gray-600">-1</span>
                            ) : (
                              liveAdjustedScore
                            )}
                          </td>
                          <td className="px-4 py-3 whitespace-nowrap">
                            {(() => {
                              const count = scoreChanges.filter((c) => c.examStudentId === st.id).length;
                              return (
                                <div className="flex items-center gap-1.5">
                                  <button
                                    type="button"
                                    onClick={() => setHistoryStudentId(st.id)}
                                    className="px-2 py-1 rounded-lg border border-gray-200 text-[11px] font-semibold text-gray-700 hover:bg-gray-50"
                                  >
                                    Geçmiş ({count})
                                  </button>
                                  {count > 0 && (
                                    <button
                                      type="button"
                                      disabled={revertScoreMutation.isPending}
                                      onClick={() => {
                                        if (requireReason()) revertScoreMutation.mutate(st.id);
                                      }}
                                      className="px-2 py-1 rounded-lg border border-red-200 bg-red-50 text-[11px] font-semibold text-red-700"
                                      title="Bu öğrencinin son not değişikliğini geri al"
                                    >
                                      Geri al
                                    </button>
                                  )}
                                </div>
                              );
                            })()}
                          </td>
                          {showLiveLetterGrade && liveTermResult && (
                            <td className="px-4 py-3">
                              <div className="flex items-center gap-2">
                                <span
                                  className={`px-2.5 py-1 rounded-lg text-xs font-extrabold border ${
                                    liveTermResult.letterGrade === 'FF'
                                      ? 'bg-red-50 text-red-700 border-red-200'
                                      : liveTermResult.letterGrade === 'DC'
                                      ? 'bg-amber-50 text-amber-700 border-amber-200'
                                      : 'bg-emerald-50 text-emerald-700 border-emerald-200'
                                  }`}
                                >
                                  {liveTermResult.letterGrade}
                                </span>
                                <div className="text-[11px] leading-tight text-gray-500">
                                  <div className="font-semibold text-gray-700">
                                    Ort: {liveTermResult.termScore.toFixed(1)}
                                  </div>
                                  <div>
                                    Vize:{' '}
                                    {midtermScore === null
                                      ? '-'
                                      : midtermScore < 0
                                      ? '-1 (Girmedi)'
                                      : midtermScore}
                                    {exam?.examType === 'Makeup' && existingFinalScore !== null && (
                                      <>
                                        {' · '}Final:{' '}
                                        {existingFinalScore < 0 ? '-1' : existingFinalScore}
                                      </>
                                    )}
                                  </div>
                                </div>
                              </div>
                            </td>
                          )}
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>

              {/* Not değişiklik geçmişi */}
              <div className="border border-gray-100 rounded-xl p-4 space-y-2">
                <div className="flex items-center justify-between">
                  <h3 className="text-sm font-bold text-gray-900">
                    Not değişiklik geçmişi
                    {historyStudentId !== null && (
                      <span className="ml-2 text-xs font-semibold text-gray-500">
                        Öğrenci {scoresData?.students.find((x) => x.id === historyStudentId)?.studentNumber}
                      </span>
                    )}
                  </h3>
                  {historyStudentId !== null && (
                    <button
                      type="button"
                      onClick={() => setHistoryStudentId(null)}
                      className="text-xs font-semibold text-blue-700"
                    >
                      Tüm değişiklikleri göster
                    </button>
                  )}
                </div>
                {(() => {
                  const rows = scoreChanges.filter(
                    (c) => historyStudentId === null || c.examStudentId === historyStudentId
                  );
                  if (rows.length === 0) {
                    return <p className="text-xs text-gray-400">Henüz not değişikliği yok.</p>;
                  }
                  return (
                    <div className="overflow-x-auto max-h-64 overflow-y-auto">
                      <table className="w-full text-left text-xs">
                        <thead className="bg-gray-50 text-gray-600">
                          <tr>
                            <th className="px-3 py-2">Tarih</th>
                            <th className="px-3 py-2">Kullanıcı</th>
                            <th className="px-3 py-2">Öğrenci No</th>
                            <th className="px-3 py-2">Alan</th>
                            <th className="px-3 py-2">Eski → Yeni</th>
                            <th className="px-3 py-2">Gerekçe</th>
                          </tr>
                        </thead>
                        <tbody className="divide-y divide-gray-100">
                          {rows.map((c) => (
                            <tr key={c.id} className={c.isRevert ? 'bg-red-50/40' : ''}>
                              <td className="px-3 py-1.5 whitespace-nowrap">
                                {new Date(c.changedAt).toLocaleString('tr-TR')}
                              </td>
                              <td className="px-3 py-1.5">{c.changedBy ?? '-'}</td>
                              <td className="px-3 py-1.5 font-mono">{c.studentNumber}</td>
                              <td className="px-3 py-1.5">
                                {c.fieldLabel}
                                {c.isRevert && (
                                  <span className="ml-1 text-[10px] font-bold text-red-700">(geri alma)</span>
                                )}
                              </td>
                              <td className="px-3 py-1.5 font-semibold whitespace-nowrap">
                                {c.oldValue ?? '-'} → {c.newValue ?? '-'}
                              </td>
                              <td className="px-3 py-1.5 text-gray-700">{c.reason}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  );
                })()}
              </div>

              {/* İlerleme Butonunun Üstünde Canlı Sınav İstatistik Kartları */}
              <div className="grid grid-cols-2 md:grid-cols-3 lg:grid-cols-6 gap-3.5 pt-2">
                <div className="bg-gray-50/70 rounded-2xl border border-gray-100 p-4">
                  <div className="flex items-center justify-between text-[11px] font-bold text-gray-400 uppercase">
                    <span>SINAVA GİREN</span>
                    <Users className="w-4 h-4 text-[#F5C518]" />
                  </div>
                  <p className="text-2xl font-extrabold text-gray-900 mt-2">
                    {liveScoreStats.participatedCount}
                    <span className="text-sm font-semibold text-gray-400">
                      {' '}
                      / {liveScoreStats.totalStudents}
                    </span>
                  </p>
                </div>

                <div className="bg-gray-50/70 rounded-2xl border border-gray-100 p-4">
                  <div className="flex items-center justify-between text-[11px] font-bold text-gray-400 uppercase">
                    <span>ORTALAMA PUAN</span>
                    <TrendingUp className="w-4 h-4 text-blue-500" />
                  </div>
                  <p className="text-2xl font-extrabold text-gray-900 mt-2">
                    {liveScoreStats.averageScore.toFixed(1)}
                  </p>
                </div>

                <div className="bg-gray-50/70 rounded-2xl border border-gray-100 p-4">
                  <div className="flex items-center justify-between text-[11px] font-bold text-gray-400 uppercase">
                    <span>BAŞARI ORANI</span>
                    <Award className="w-4 h-4 text-emerald-500" />
                  </div>
                  <p className="text-2xl font-extrabold text-gray-900 mt-2">
                    %{liveScoreStats.successRate.toFixed(1)}
                  </p>
                </div>

                <div className="bg-gray-50/70 rounded-2xl border border-gray-100 p-4">
                  <div className="flex items-center justify-between text-[11px] font-bold text-gray-400 uppercase">
                    <span>MEDYAN</span>
                    <Activity className="w-4 h-4 text-purple-500" />
                  </div>
                  <p className="text-2xl font-extrabold text-gray-900 mt-2">
                    {liveScoreStats.medianScore.toFixed(1)}
                  </p>
                </div>

                <div className="bg-gray-50/70 rounded-2xl border border-gray-100 p-4">
                  <div className="flex items-center justify-between text-[11px] font-bold text-gray-400 uppercase">
                    <span>STANDART SAPMA</span>
                    <BarChart3 className="w-4 h-4 text-amber-500" />
                  </div>
                  <p className="text-2xl font-extrabold text-gray-900 mt-2">
                    {liveScoreStats.stdDev.toFixed(1)}
                  </p>
                </div>

                <div className="bg-gray-50/70 rounded-2xl border border-gray-100 p-4">
                  <div className="flex items-center justify-between text-[11px] font-bold text-gray-400 uppercase">
                    <span>MİN / MAKS</span>
                    <UserCheck className="w-4 h-4 text-rose-500" />
                  </div>
                  <p className="text-2xl font-extrabold text-gray-900 mt-2">
                    {liveScoreStats.minScore} / {liveScoreStats.maxScoreAchieved}
                  </p>
                </div>
              </div>

              <div className="flex justify-between pt-2">
                <button
                  type="button"
                  onClick={() => setActiveStep(isOpenEnded ? 1 : 3)}
                  className="px-5 py-2.5 rounded-xl border border-gray-200 text-sm font-semibold text-gray-700 hover:bg-gray-50"
                >
                  Geri
                </button>
                <button
                  type="button"
                  onClick={() => setActiveStep(5)}
                  className="bg-[#F5C518] hover:bg-[#E0B10F] text-gray-900 font-semibold px-6 py-2.5 rounded-xl text-sm"
                >
                  Devam Et
                </button>
              </div>
            </div>
          )}

          {/* STEP 5: ÖĞRENME ÇIKTILARI */}
          {activeStep === 5 && (
            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-8 space-y-6">
              {isOpenEnded && (
                <div className="rounded-2xl border border-amber-200 bg-amber-50/50 p-5 space-y-3">
                  <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
                    <div>
                      <h3 className="text-sm font-bold text-gray-900">
                        Açık Uçlu (Klasik) Soru Sayısı
                      </h3>
                      <p className="text-xs text-gray-600 mt-0.5">
                        Sınavda kaç adet açık uçlu soru sorulduğunu belirleyin ve aşağıdan hangi sorunun hangi öğrenme çıktısıyla eşleştiğini seçin.
                      </p>
                    </div>
                    <div className="flex items-center gap-2 shrink-0">
                      <label className="text-xs font-semibold text-gray-700">Soru Sayısı:</label>
                      <input
                        type="number"
                        min={1}
                        max={200}
                        value={questionCount}
                        onChange={(e) => {
                          const nextCount = Math.max(
                            1,
                            Math.min(200, Number(e.target.value) || 1)
                          );
                          setQuestionCount(nextCount);
                          setMappings((prev) => clampMappings(prev, nextCount));
                        }}
                        className="w-20 px-3 py-1.5 rounded-xl border border-gray-300 bg-white text-sm font-bold text-gray-900 text-center"
                      />
                    </div>
                  </div>
                  <div className="flex flex-wrap items-center gap-1.5 pt-1">
                    <span className="text-[11px] font-medium text-gray-500 mr-1">
                      Hızlı Seçim:
                    </span>
                    {[2, 3, 4, 5, 6, 8, 10].map((cnt) => (
                      <button
                        key={cnt}
                        type="button"
                        onClick={() => {
                          setQuestionCount(cnt);
                          setMappings((prev) => clampMappings(prev, cnt));
                        }}
                        className={`px-2.5 py-1 rounded-lg text-xs font-semibold transition-colors cursor-pointer ${
                          questionCount === cnt
                            ? 'bg-[#F5C518] text-gray-900'
                            : 'bg-white border border-gray-200 text-gray-600 hover:bg-gray-50'
                        }`}
                      >
                        {cnt} Soru
                      </button>
                    ))}
                  </div>
                </div>
              )}

              <div>
                <h2 className="text-lg font-bold text-gray-900 flex items-center gap-2">Öğrenme Çıktıları
                  <HelpTip text="Her soruyu dersin öğrenme çıktılarıyla eşleştirin (yapay zekâ önerisi alabilirsiniz), sonra “Sınavı Tamamla ve Analiz Raporuna Git” ile sınavı tamamlayın." />
                </h2>
                <p className="text-xs text-gray-500 mt-1">
                  Çıktılar ders açılışının bağlı olduğu sürümden gelir ve burada değiştirilemez. Her çıktıyı ölçen soruları
                  işaretleyin.
                </p>
              </div>

              <OutcomeMappingStep
                outcomes={savedOutcomes ?? []}
                mappings={mappings}
                questionCount={questionCount}
                onChange={setMappings}
                links={links}
                onLinksChange={setLinks}
                examId={numericExamId}
                questionTexts={questionTexts}
                onQuestionTextsChange={setQuestionTexts}
              />

              <div className="flex justify-between pt-2">
                <button
                  type="button"
                  onClick={() => setActiveStep(4)}
                  className="px-5 py-2.5 rounded-xl border border-gray-200 text-sm font-semibold text-gray-700 hover:bg-gray-50"
                >
                  Geri
                </button>
                <button
                  type="button"
                  disabled={completeExamMutation.isPending}
                  onClick={() => completeExamMutation.mutate()}
                  className="bg-[#F5C518] hover:bg-[#E0B10F] text-gray-900 font-semibold px-6 py-2.5 rounded-xl text-sm"
                >
                  {completeExamMutation.isPending
                    ? 'Tamamlanıyor...'
                    : 'Sınavı Tamamla ve Analiz Raporuna Git'}
                </button>
              </div>
            </div>
          )}
        </div>
      )}

      {/* Bonus Ekle Modalı */}
      {showBonusModal && (
        <div className="fixed inset-0 z-50 bg-black/40 flex items-center justify-center p-4">
          <div className="bg-white rounded-2xl max-w-sm w-full p-6 space-y-4 shadow-xl">
            <h3 className="text-base font-bold text-gray-900">Toplu Bonus Puan Ekle</h3>
            <p className="text-xs text-gray-500">
              Girilen bonus puan tüm öğrencilere uygulanır (toplam puan maksimum {maxScore} ile
              sınırlandırılır). Gerekçe: <strong>{correctionReason.trim() || '— (önce gerekçe alanını doldurun)'}</strong>
            </p>
            <input
              type="number"
              value={bonusAmount}
              onChange={(e) => setBonusAmount(e.target.value)}
              className="w-full px-3.5 py-2 rounded-xl border border-gray-200 text-sm"
            />
            <div className="flex justify-end gap-2">
              <button
                type="button"
                onClick={() => setShowBonusModal(false)}
                className="px-4 py-2 rounded-xl border border-gray-200 text-xs font-semibold text-gray-600"
              >
                İptal
              </button>
              <button
                type="button"
                onClick={() => {
                  if (requireReason()) bonusMutation.mutate();
                  else setShowBonusModal(false);
                }}
                className="px-4 py-2 rounded-xl bg-[#F5C518] text-xs font-semibold text-gray-900"
              >
                Uygula
              </button>
            </div>
          </div>
        </div>
      )}
    </AppLayout>
  );
};
