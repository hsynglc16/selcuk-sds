import React, { useState } from 'react';
import { HelpTip } from '../components/HelpTip';
import { useParams, useNavigate } from 'react-router-dom';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import {
  ClipboardList,
  ClipboardCheck,
  GraduationCap,
  RotateCw,
  BarChart3,
  ChevronDown,
  ChevronUp,
  Plus,
  SquarePen,
  TrendingUp,
  BookOpen,
  FileSpreadsheet,
  X,
  Lock,
  Layers,
} from 'lucide-react';
import { AppLayout } from '../components/AppLayout';
import { OfferingTeamPanel } from '../components/OfferingTeamPanel';
import { OutcomeSetUpgradeBanner } from '../components/OutcomeSetUpgradeBanner';
import { examsApi, extractErrorMessage, offeringsApi } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { getOfferingCapabilities, STAFF_ROLE_LABELS, TERM_SEASON_LABELS, TERM_STATUS_LABELS } from '../lib/access';
import type { EvaluationType, ExamSummaryDto, ExamType } from '../types';

interface ExamCardDefinition {
  examType: ExamType;
  label: string;
  iconBg: string;
  icon: React.ReactNode;
}

const EXAM_CARDS: ExamCardDefinition[] = [
  {
    examType: 'Midterm',
    label: 'Vize',
    iconBg: 'bg-[#EEF4FF]',
    icon: <ClipboardCheck className="w-6 h-6 text-[#1E293B]" />,
  },
  {
    examType: 'Final',
    label: 'Final',
    iconBg: 'bg-[#ECFDF3]',
    icon: <GraduationCap className="w-6 h-6 text-[#1E293B]" />,
  },
  {
    examType: 'Makeup',
    label: 'Bütünleme',
    iconBg: 'bg-[#FFF6ED]',
    icon: <RotateCw className="w-6 h-6 text-[#1E293B]" />,
  },
];

type DetailTab = 'exams' | 'team';

export const OfferingDetailPage: React.FC = () => {
  const { offeringId: offeringIdParam } = useParams<{ offeringId: string }>();
  const offeringId = Number(offeringIdParam);
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { profile } = useAuth();
  const [activeTab, setActiveTab] = useState<DetailTab>('exams');

  const [openExamType, setOpenExamType] = useState<ExamType | null>(null);
  const [typeModalExam, setTypeModalExam] = useState<{
    examType: ExamType;
    label: string;
  } | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const validId = Number.isFinite(offeringId) && offeringId > 0;

  const { data: offering, isLoading: offeringLoading } = useQuery({
    queryKey: ['offering', offeringId],
    queryFn: () => offeringsApi.get(offeringId),
    enabled: validId,
    retry: false,
  });

  const capabilities = getOfferingCapabilities(profile, offering);

  const { data: exams = [] } = useQuery({
    queryKey: ['offering-exams', offeringId],
    queryFn: () => offeringsApi.listExams(offeringId),
    enabled: validId && !!offering,
    staleTime: 0,
    refetchOnMount: 'always',
  });

  const examByType = exams.reduce<Partial<Record<ExamType, ExamSummaryDto>>>((acc, ex) => {
    acc[ex.examType] = ex;
    return acc;
  }, {});

  // Sınavlar sırayla girilir: Final için Vize, Bütünleme için Final girişi tamamlanmış olmalı (backend de zorlar).
  const lockReasonFor = (examType: ExamType): string | null => {
    if (examType === 'Final' && !examByType.Midterm?.isCompleted) {
      return 'Vize sınavının girişi tamamlanmadan Final girişi yapılamaz.';
    }
    if (examType === 'Makeup' && !examByType.Final?.isCompleted) {
      return 'Final sınavının girişi tamamlanmadan Bütünleme girişi yapılamaz.';
    }
    return null;
  };

  // Dönem değerlendirme kuralı: Derste en az 2 sınav (örn. Vize + Final veya Vize + Bütünleme) girilmiş olmalı
  const enteredExamsCount = Object.values(examByType).filter(Boolean).length;
  const canOpenTermEvaluation = enteredExamsCount >= 2;

  const startExamMutation = useMutation({
    mutationFn: (params: { examType: ExamType; evaluationType: EvaluationType }) =>
      examsApi.createOrGet(offeringId, {
        examType: params.examType,
        evaluationType: params.evaluationType,
        maxScore: 100,
        questionCount: params.evaluationType === 'OpenEnded' ? 5 : 25,
        bookletCount: 1,
      }),
    onSuccess: async (exam, variables) => {
      localStorage.setItem(`selcuk_sds_eval_type_${exam.id}`, variables.evaluationType);
      queryClient.setQueryData<ExamSummaryDto[]>(['offering-exams', offeringId], (prev = []) => {
        const filtered = prev.filter((e) => e.examType !== exam.examType && e.id !== exam.id);
        return [...filtered, exam];
      });
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['offering-exams', offeringId] }),
        queryClient.invalidateQueries({ queryKey: ['offering', offeringId] }),
        queryClient.invalidateQueries({ queryKey: ['offerings'] }),
      ]);
      setTypeModalExam(null);
      navigate(`/offerings/${offeringId}/exams/${exam.id}/wizard`);
    },
    onError: (err) => {
      setActionError(extractErrorMessage(err, 'Sınav başlatılamadı.'));
    },
  });

  const handleToggleCard = (examType: ExamType) => {
    setOpenExamType((prev) => (prev === examType ? null : examType));
  };

  if (offeringLoading) {
    return (
      <AppLayout
        breadcrumbs={[
          { label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' },
          { label: 'Yükleniyor...' },
        ]}
      >
        <div className="h-56 bg-white rounded-2xl border border-gray-100 animate-pulse" />
      </AppLayout>
    );
  }

  if (!offering) {
    return (
      <AppLayout
        breadcrumbs={[
          { label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' },
          { label: 'Ders Bulunamadı' },
        ]}
      >
        <div className="bg-white rounded-2xl border border-gray-100 p-8 text-center">
          <p className="text-sm text-gray-600">Ders bulunamadı veya bu derse erişim yetkiniz yok.</p>
        </div>
      </AppLayout>
    );
  }

  return (
    <AppLayout
      breadcrumbs={[
        { label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' },
        { label: offering.courseName },
      ]}
    >
      {/* Ders Başlığı */}
      <div className="mb-6">
        <h1 className="text-2xl font-bold text-gray-900 tracking-tight flex items-center gap-2">
          {offering.courseName}
          <HelpTip text="Sınavlar sekmesinde Vize, Final ve Bütünleme sırayla girilir; her kartta sınav girişi, analiz ve rapor vardır. Dönem Değerlendirme ve Sürekli İyileştirme kartları dönem sonu içindir. Ders Ekibi sekmesinde sorumlu ve yardımcıları görürsünüz; sorumlu yardımcı atayabilir." />
        </h1>
        <p className="text-sm text-gray-500 mt-1">
          {offering.courseCode} · {offering.departmentName} · {offering.academicYear}{' '}
          {TERM_SEASON_LABELS[offering.season]} ({TERM_STATUS_LABELS[offering.termStatus]})
          {capabilities.staffRole && (
            <span className="ml-2 inline-block px-2 py-0.5 rounded-md border border-[#E0B10F]/60 bg-[#FFD600]/30 text-[11px] font-semibold text-gray-900">
              {STAFF_ROLE_LABELS[capabilities.staffRole]}
            </span>
          )}
        </p>
      </div>

      {(capabilities.isReadOnly || !capabilities.canEditExams) && (
        <div className="mb-5 flex items-start gap-2 rounded-xl bg-gray-50 border border-gray-200 px-4 py-3 text-xs text-gray-700">
          <Lock className="w-4 h-4 shrink-0 mt-0.5 text-gray-500" />
          <span>
            {capabilities.isReadOnly
              ? 'Bu derse atanmadığınız için sınav ve notları yalnızca görüntüleyebilirsiniz.'
              : capabilities.canCorrectScores
              ? 'Dönem kapalı: yalnızca gerekçe belirterek not düzeltmesi yapabilirsiniz.'
              : offering.termStatus === 'Draft'
              ? 'Dönem henüz taslak durumda; sınav girişi dönem aktifleştiğinde açılır.'
              : 'Bu dönem yazmaya kapalı; kayıtlar yalnızca görüntülenebilir.'}
          </span>
        </div>
      )}

      <OutcomeSetUpgradeBanner offering={offering} canUpgrade={capabilities.canUpgradeOutcomeSet} />

      <div role="tablist" aria-label="Ders sekmeleri" className="mb-6 flex gap-1 border-b border-gray-200">
        {(
          [
            ['exams', 'Sınavlar'],
            ['team', 'Ders Ekibi'],
          ] as const
        ).map(([tab, label]) => (
          <button
            key={tab}
            type="button"
            role="tab"
            aria-selected={activeTab === tab}
            onClick={() => setActiveTab(tab)}
            className={`px-4 py-2.5 text-sm font-semibold -mb-px border-b-2 transition ${
              activeTab === tab
                ? 'border-[#F5C518] text-gray-900'
                : 'border-transparent text-gray-500 hover:text-gray-800'
            }`}
          >
            {label}
          </button>
        ))}
      </div>

      {activeTab === 'team' && <OfferingTeamPanel offering={offering} capabilities={capabilities} />}

      {actionError && (
        <div className="mb-5 rounded-xl bg-red-50 border border-red-200 px-4 py-3 text-xs text-red-700">
          {actionError}
        </div>
      )}

      {/* 4 YAN YANA KART: Vize, Final, Bütünleme, Dönem Değerlendirme */}
      {activeTab === 'exams' && (
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-5 items-start">
        {EXAM_CARDS.map((card) => {
          const isOpen = openExamType === card.examType;
          const existingExam = examByType[card.examType];
          const lockReason = existingExam ? null : lockReasonFor(card.examType);
          const canCreate = !existingExam && capabilities.canEditExams && !lockReason;
          const canEdit = Boolean(existingExam) && capabilities.canEditScores;

          return (
            <div key={card.examType} className="flex flex-col gap-3">
              {/* Sınav Kartı */}
              <button
                type="button"
                onClick={() => handleToggleCard(card.examType)}
                className={`w-full bg-white rounded-2xl p-8 flex flex-col items-center justify-center gap-5 transition cursor-pointer shadow-2xs ${
                  isOpen
                    ? 'border-2 border-blue-500 ring-2 ring-blue-100'
                    : 'border border-gray-100 hover:border-gray-200 hover:shadow-sm'
                }`}
              >
                <div
                  className={`w-14 h-14 rounded-2xl ${card.iconBg} flex items-center justify-center`}
                >
                  {card.icon}
                </div>

                <div className="flex items-center gap-1.5 text-sm font-semibold text-gray-900">
                  <span>{card.label}</span>
                  {isOpen ? (
                    <ChevronUp className="w-4 h-4 text-gray-700" />
                  ) : (
                    <ChevronDown className="w-4 h-4 text-gray-700" />
                  )}
                </div>
              </button>

              {/* Kartın Altında Açılan Sarı Çerçeveli Menü */}
              {isOpen && (
                <div className="bg-white rounded-2xl border border-gray-200/80 border-l-4 border-l-[#F5C518] p-4 space-y-2.5 shadow-xs">
                  {/* 1. Yeni Sınav Girişi: Sınav yoksa AKTİF, sınav varsa PASİF */}
                  <button
                    type="button"
                    disabled={!canCreate}
                    onClick={() => {
                      if (canCreate) {
                        setTypeModalExam({ examType: card.examType, label: card.label });
                      }
                    }}
                    className={`w-full flex items-center gap-2.5 px-4 py-2.5 rounded-xl border border-gray-200 text-xs font-semibold transition ${
                      !canCreate
                        ? 'bg-gray-50 opacity-50 cursor-not-allowed pointer-events-none text-gray-400'
                        : 'bg-white hover:bg-gray-50 text-gray-900 cursor-pointer'
                    }`}
                  >
                    {lockReason ? (
                      <Lock className="w-4 h-4 text-gray-400" aria-hidden="true" />
                    ) : (
                      <Plus className={`w-4 h-4 ${!canCreate ? 'text-gray-400' : 'text-gray-800'}`} />
                    )}
                    <span>Yeni Sınav Girişi</span>
                  </button>
                  {lockReason && capabilities.canEditExams && (
                    <p className="text-[11px] text-gray-500 px-1">{lockReason}</p>
                  )}

                  {/* 2. Sınavı Düzenle: Sınav yoksa PASİF, sınav varsa AKTİF */}
                  <button
                    type="button"
                    disabled={!canEdit}
                    onClick={() => {
                      if (existingExam && canEdit) {
                        navigate(`/offerings/${offeringId}/exams/${existingExam.id}/wizard`);
                      }
                    }}
                    className={`w-full flex items-center gap-2.5 px-4 py-2.5 rounded-xl border border-gray-200 text-xs font-medium transition ${
                      !canEdit
                        ? 'bg-gray-50 opacity-50 cursor-not-allowed pointer-events-none text-gray-400'
                        : 'bg-white hover:bg-gray-50 text-gray-700 cursor-pointer'
                    }`}
                  >
                    <SquarePen className={`w-4 h-4 ${!canEdit ? 'text-gray-400' : 'text-gray-500'}`} />
                    <span>{capabilities.canCorrectScores ? 'Not Düzeltme' : 'Sınavı Düzenle'}</span>
                  </button>

                  {/* 3. Analiz: Sınav yoksa PASİF, sınav varsa AKTİF */}
                  <button
                    type="button"
                    disabled={!existingExam}
                    onClick={() => {
                      if (existingExam) {
                        navigate(`/offerings/${offeringId}/exams/${existingExam.id}/analysis`);
                      }
                    }}
                    className={`w-full flex items-center gap-2.5 px-4 py-2.5 rounded-xl text-xs font-semibold transition ${
                      !existingExam
                        ? 'border border-gray-200 bg-gray-100 opacity-50 cursor-not-allowed pointer-events-none text-gray-400'
                        : 'bg-[#F5C518] hover:bg-[#E0B10F] text-gray-900 cursor-pointer'
                    }`}
                  >
                    <TrendingUp className={`w-4 h-4 ${!existingExam ? 'text-gray-400' : 'text-gray-800'}`} />
                    <span>Analiz</span>
                  </button>
                </div>
              )}
            </div>
          );
        })}

        {/* 4. Kart: Dönem Değerlendirme */}
        <button
          type="button"
          disabled={!canOpenTermEvaluation}
          onClick={() => {
            if (canOpenTermEvaluation) {
              navigate(`/offerings/${offeringId}/term-evaluation`);
            }
          }}
          title={
            canOpenTermEvaluation
              ? 'Dönem Değerlendirme ve Harf Notları'
              : 'En az 2 sınav (Vize + Final veya Vize + Bütünleme) girilmeden Dönem Değerlendirme açılmaz.'
          }
          className={`w-full rounded-2xl p-8 flex flex-col items-center justify-center gap-5 border transition ${
            canOpenTermEvaluation
              ? 'bg-white border-gray-100 hover:border-gray-200 hover:shadow-sm cursor-pointer text-gray-900'
              : 'bg-white/60 border-gray-100 text-gray-400 cursor-not-allowed'
          }`}
        >
          <div
            className={`w-14 h-14 rounded-2xl flex items-center justify-center ${
              canOpenTermEvaluation ? 'bg-amber-50 text-gray-900' : 'bg-gray-100/80 text-gray-400'
            }`}
          >
            <BarChart3 className="w-6 h-6" />
          </div>
          <span className="text-sm font-medium">Dönem Değerlendirme</span>
        </button>

        {/* 5. Kart: Sürekli İyileştirme (MÜDEK) ve Soru Bankası */}
        <button
          type="button"
          onClick={() => navigate(`/offerings/${offeringId}/improvement`)}
          className="w-full rounded-2xl p-8 flex flex-col items-center justify-center gap-5 border transition bg-white border-gray-100 hover:border-gray-200 hover:shadow-sm cursor-pointer text-gray-900"
        >
          <div className="w-14 h-14 rounded-2xl flex items-center justify-center bg-indigo-50 text-gray-900">
            <ClipboardList className="w-6 h-6" aria-hidden="true" />
          </div>
          <span className="text-sm font-medium text-center">Sürekli İyileştirme ve Soru Bankası</span>
        </button>
      </div>
      )}

      {/* SINAV GİRİŞ TÜRÜ SEÇİM MODALI (Çoktan Seçmeli / Açık Uçlu) */}
      {typeModalExam && (
        <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
          <div className="bg-white rounded-2xl shadow-2xl border border-gray-100 max-w-lg w-full p-7 relative">
            <button
              type="button"
              onClick={() => setTypeModalExam(null)}
              className="absolute top-5 right-5 text-gray-400 hover:text-gray-700 cursor-pointer"
            >
              <X className="w-5 h-5" />
            </button>

            <h3 className="text-base font-bold text-gray-900">
              {typeModalExam.label} için sınav giriş türü seçin
            </h3>
            <p className="mt-1 text-xs text-gray-500">
              Devam etmeden önce hangi sınav türü ile ilerleyeceğinizi belirleyin.
            </p>

            <div className="mt-5 space-y-3.5">
              {/* Çoktan Seçmeli */}
              <button
                type="button"
                disabled={startExamMutation.isPending}
                onClick={() =>
                  startExamMutation.mutate({
                    examType: typeModalExam.examType,
                    evaluationType: 'MultipleChoice',
                  })
                }
                className="w-full text-left rounded-2xl border border-gray-200 hover:border-[#F5C518] hover:bg-amber-50/20 p-4 flex items-center gap-4 transition cursor-pointer"
              >
                <div className="w-10 h-10 rounded-xl bg-gray-50 border border-gray-100 flex items-center justify-center text-gray-700 shrink-0">
                  <BookOpen className="w-5 h-5" />
                </div>
                <div>
                  <div className="text-sm font-bold text-gray-900">Çoktan Seçmeli</div>
                  <div className="text-xs text-gray-500 mt-0.5">
                    Optik ve cevap anahtarı odaklı mevcut akışa devam edin.
                  </div>
                </div>
              </button>

              {/* Açık Uçlu */}
              <button
                type="button"
                disabled={startExamMutation.isPending}
                onClick={() =>
                  startExamMutation.mutate({
                    examType: typeModalExam.examType,
                    evaluationType: 'OpenEnded',
                  })
                }
                className="w-full text-left rounded-2xl border border-gray-200 hover:border-[#F5C518] hover:bg-amber-50/20 p-4 flex items-center gap-4 transition cursor-pointer"
              >
                <div className="w-10 h-10 rounded-xl bg-gray-50 border border-gray-100 flex items-center justify-center text-gray-700 shrink-0">
                  <FileSpreadsheet className="w-5 h-5" />
                </div>
                <div>
                  <div className="text-sm font-bold text-gray-900">Açık Uçlu (Klasik)</div>
                  <div className="text-xs text-gray-500 mt-0.5">
                    Öğrenci numarası, ad soyad ve klasik sınav puanlarını içeren tek bir sınıf listesi (.xlsx) ile devam edin.
                  </div>
                </div>
              </button>

              {/* Karma */}
              <button
                type="button"
                disabled={startExamMutation.isPending}
                onClick={() =>
                  startExamMutation.mutate({
                    examType: typeModalExam.examType,
                    evaluationType: 'Mixed',
                  })
                }
                className="w-full text-left rounded-2xl border border-gray-200 hover:border-[#F5C518] hover:bg-amber-50/20 p-4 flex items-center gap-4 transition cursor-pointer"
              >
                <div className="w-10 h-10 rounded-xl bg-gray-50 border border-gray-100 flex items-center justify-center text-gray-700 shrink-0">
                  <Layers className="w-5 h-5" />
                </div>
                <div>
                  <div className="text-sm font-bold text-gray-900">Karma (Test + Klasik)</div>
                  <div className="text-xs text-gray-500 mt-0.5">
                    Test soruları optikten, klasik soruların puanları sınıf listesindeki "Soru N" sütunlarından okunur.
                  </div>
                </div>
              </button>
            </div>
          </div>
        </div>
      )}
    </AppLayout>
  );
};
