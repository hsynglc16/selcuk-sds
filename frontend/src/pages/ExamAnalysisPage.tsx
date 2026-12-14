import React, { useState } from 'react';
import { HelpTip } from '../components/HelpTip';
import { Link, useParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import {
  Activity,
  Award,
  BarChart3,
  Download,
  FileText,
  Printer,
  TrendingUp,
  UserCheck,
  Users,
} from 'lucide-react';
import {
  Bar,
  BarChart,
  CartesianGrid,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import { AppLayout } from '../components/AppLayout';
import { ImprovementSuggestionsPanel } from '../components/ai/ImprovementSuggestionsPanel';
import { examsApi, extractErrorMessage, offeringsApi } from '../api/client';
import { SignatureBlock } from '../components/report/SignatureBlock';
import { signersFromStaff } from '../lib/reportSigners';
import type { ExamType } from '../types';
import { saveBlob } from '../lib/download';

const EXAM_TYPE_LABELS: Record<ExamType, string> = {
  Midterm: 'Vize',
  Final: 'Final',
  Makeup: 'Bütünleme',
};

export const ExamAnalysisPage: React.FC = () => {
  const { offeringId, examId } = useParams<{ offeringId: string; examId: string }>();
  const numericOfferingId = Number(offeringId);
  const numericExamId = Number(examId);

  const [selectedStudentId, setSelectedStudentId] = useState<number | undefined>(undefined);
  const [downloading, setDownloading] = useState(false);

  const { data: report, isLoading, error } = useQuery({
    queryKey: ['exam-analysis', numericExamId],
    queryFn: () => examsApi.getAnalysis(numericExamId),
    enabled: Number.isFinite(numericExamId) && numericExamId > 0,
  });

  const { data: examSummary } = useQuery({
    queryKey: ['exam', numericExamId],
    queryFn: () => examsApi.get(numericExamId),
    enabled: Number.isFinite(numericExamId) && numericExamId > 0,
  });

  const { data: offering } = useQuery({
    queryKey: ['offering', numericOfferingId],
    queryFn: () => offeringsApi.get(numericOfferingId),
    enabled: Number.isFinite(numericOfferingId) && numericOfferingId > 0,
  });

  const storedEvalType = localStorage.getItem(`selcuk_sds_eval_type_${numericExamId}`);
  const isOpenEnded =
    storedEvalType === 'OpenEnded' ||
    report?.evaluationType === 'OpenEnded' ||
    examSummary?.evaluationType === 'OpenEnded' ||
    Boolean(
      examSummary &&
        examSummary.opticalRecordCount === 0 &&
        examSummary.questionKeyCount === 0
    );

  const activeStudent =
    report?.students.find((s) => s.studentId === selectedStudentId) ??
    report?.selectedStudent ??
    report?.students[0] ??
    null;

  const handleDownloadExcel = async () => {
    try {
      setDownloading(true);
      const blob = await examsApi.exportExcel(numericExamId);
      saveBlob(blob, `${report?.courseCode || 'Ders'}_${report?.examType || 'Sinav'}_Sinav_Basarisi_Analiz_ve_Degerlendirme_Formu.xlsx`);
    } finally {
      setDownloading(false);
    }
  };

  const examTypeName = report ? EXAM_TYPE_LABELS[report.examType] : 'Vize';

  return (
    <AppLayout
      breadcrumbs={[
        { label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' },
        {
          label: report?.courseName || offering?.courseName || 'Ders',
          to: `/offerings/${numericOfferingId}`,
        },
        { label: examTypeName, to: `/offerings/${numericOfferingId}` },
        { label: 'Sınav Başarı Analiz Raporu' },
      ]}
    >
      {isLoading ? (
        <div className="bg-white rounded-2xl border border-gray-100 p-12 text-center text-sm text-gray-500">
          Analiz raporu hazırlanıyor...
        </div>
      ) : error || !report ? (
        // e.g. 403 "Rapor gönderilmedi": a head sees the analysis only after the instructor submits the report.
        <div role="alert" className="bg-amber-50 border border-amber-200 rounded-2xl p-8 text-center text-sm text-amber-900">
          {extractErrorMessage(error, 'Analiz raporu yüklenemedi.')}
        </div>
      ) : (
        <div className="max-w-6xl mx-auto space-y-6">
          {/* Başlık ve Aksiyonlar */}
          <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 flex flex-col sm:flex-row sm:items-center justify-between gap-4">
            <div>
              <h1 className="text-xl font-bold text-gray-900 flex items-center gap-2">
                Sınav Başarı Analiz Raporu
                <HelpTip text="Ortalama, başarı oranı, puan dağılımı ve soru bazlı analiz. p (güçlük) 0,30’un altında zor, 0,80’in üstünde kolaydır; D (ayırt edicilik) 0,20’nin altındaysa soru gözden geçirilmelidir. Sağ üstten rapora geçebilir veya Excel indirebilirsiniz." />
              </h1>
              <p className="text-xs text-gray-500 mt-1">
                {report.courseCode} — {report.courseName} ({report.academicYear}) • {examTypeName}
              </p>
            </div>
            <div className="flex items-center gap-2.5">
              <Link
                to={`/reports/exam/${examId}`}
                className="px-4 py-2 rounded-xl border border-gray-200 hover:bg-gray-50 text-xs font-semibold text-gray-700 flex items-center gap-1.5"
              >
                <FileText className="w-4 h-4" aria-hidden="true" />
                Rapor: değerlendirme, örnek kağıtlar ve gönderim
              </Link>
              <button
                type="button"
                onClick={() => window.print()}
                className="px-4 py-2 rounded-xl border border-gray-200 hover:bg-gray-50 text-xs font-semibold text-gray-700 flex items-center gap-1.5"
              >
                <Printer className="w-4 h-4" />
                Yazdır
              </button>
              <button
                type="button"
                disabled={downloading}
                onClick={handleDownloadExcel}
                className="px-4 py-2 rounded-xl bg-[#F5C518] hover:bg-[#E0B10F] text-xs font-semibold text-gray-900 flex items-center gap-1.5"
              >
                <Download className="w-4 h-4" />
                {downloading ? 'İndiriliyor...' : 'Excel İndir'}
              </button>
            </div>
          </div>

          {/* 6 KPI Kartı */}
          <div className="grid grid-cols-2 md:grid-cols-3 lg:grid-cols-6 gap-4">
            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4">
              <div className="flex items-center justify-between text-[11px] font-bold text-gray-400 uppercase">
                <span>TOPLAM ÖĞRENCİ</span>
                <Users className="w-4 h-4 text-[#F5C518]" />
              </div>
              <p className="text-2xl font-extrabold text-gray-900 mt-2">{report.totalStudents}</p>
            </div>

            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4">
              <div className="flex items-center justify-between text-[11px] font-bold text-gray-400 uppercase">
                <span>ORTALAMA PUAN</span>
                <TrendingUp className="w-4 h-4 text-blue-500" />
              </div>
              <p className="text-2xl font-extrabold text-gray-900 mt-2">
                {report.averageScore.toFixed(1)}
              </p>
            </div>

            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4">
              <div className="flex items-center justify-between text-[11px] font-bold text-gray-400 uppercase">
                <span>BAŞARI ORANI</span>
                <Award className="w-4 h-4 text-emerald-500" />
              </div>
              <p className="text-2xl font-extrabold text-gray-900 mt-2">
                %{report.successRate.toFixed(1)}
              </p>
            </div>

            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4">
              <div className="flex items-center justify-between text-[11px] font-bold text-gray-400 uppercase">
                <span>MEDYAN</span>
                <Activity className="w-4 h-4 text-purple-500" />
              </div>
              <p className="text-2xl font-extrabold text-gray-900 mt-2">
                {report.medianScore.toFixed(1)}
              </p>
            </div>

            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4">
              <div className="flex items-center justify-between text-[11px] font-bold text-gray-400 uppercase">
                <span>STANDART SAPMA</span>
                <BarChart3 className="w-4 h-4 text-amber-500" />
              </div>
              <p className="text-2xl font-extrabold text-gray-900 mt-2">
                {report.standardDeviation.toFixed(1)}
              </p>
            </div>

            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-4">
              <div className="flex items-center justify-between text-[11px] font-bold text-gray-400 uppercase">
                <span>MİN / MAKS</span>
                <UserCheck className="w-4 h-4 text-rose-500" />
              </div>
              <p className="text-2xl font-extrabold text-gray-900 mt-2">
                {report.minScore} / {report.maxScoreAchieved}
              </p>
            </div>
          </div>

          {/* Genel Bilgiler ve Öğrenci Performans İncelemesi */}
          <div className="grid grid-cols-1 lg:grid-cols-3 gap-6">
            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-3">
              <h2 className="text-sm font-bold text-gray-900">Genel Bilgiler</h2>
              <div className="divide-y divide-gray-100 text-xs">
                <div className="py-2 flex justify-between">
                  <span className="text-gray-500">Ders Kodu / Adı:</span>
                  <span className="font-semibold text-gray-900">
                    {report.courseCode} - {report.courseName}
                  </span>
                </div>
                <div className="py-2 flex justify-between">
                  <span className="text-gray-500">Akademik Yıl:</span>
                  <span className="font-semibold text-gray-900">{report.academicYear}</span>
                </div>
                <div className="py-2 flex justify-between">
                  <span className="text-gray-500">Sınav Türü:</span>
                  <span className="font-semibold text-gray-900">{examTypeName}</span>
                </div>
                <div className="py-2 flex justify-between">
                  <span className="text-gray-500">Soru Sayısı / Maks Puan:</span>
                  <span className="font-semibold text-gray-900">
                    {report.questionCount} Soru / {report.maxScore} Puan
                  </span>
                </div>
                <div className="py-2 flex justify-between">
                  <span className="text-gray-500">Sınava Katılan Öğrenci:</span>
                  <span className="font-semibold text-gray-900">
                    {report.participatedStudents} / {report.totalStudents}
                  </span>
                </div>
              </div>
            </div>

            <div className="lg:col-span-2 bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-4">
              <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2">
                <h2 className="text-sm font-bold text-gray-900">Öğrenci Performans İncelemesi</h2>
                <div className="flex items-center gap-2">
                <select
                  value={activeStudent?.studentId ?? ''}
                  onChange={(e) => setSelectedStudentId(Number(e.target.value))}
                  className="px-3 py-1.5 rounded-xl border border-gray-200 text-xs bg-white"
                >
                  {report.students.map((st) => (
                    <option key={st.studentId} value={st.studentId}>
                      {st.studentNumber} - {st.fullName} (
                      {st.finalExamScore < 0 ? 'Sınava Girmedi' : `${st.finalExamScore} Puan`}
                      )
                    </option>
                  ))}
                </select>
                {activeStudent && (
                  <Link
                    to={`/reports/exams/${numericExamId}/students/${activeStudent.studentId}`}
                    className="px-3 py-1.5 rounded-xl border border-gray-200 hover:bg-gray-50 text-xs font-semibold text-gray-700 flex items-center gap-1.5 print:hidden whitespace-nowrap"
                  >
                    <FileText className="w-3.5 h-3.5" aria-hidden="true" />
                    Öğrenci raporu
                  </Link>
                )}
                </div>
              </div>

              {activeStudent && (
                <div className="space-y-3">
                  <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 text-xs">
                    <div className="bg-emerald-50 rounded-xl p-3">
                      <span className="text-emerald-700 font-medium">Doğru</span>
                      <p className="text-lg font-bold text-emerald-900">
                        {activeStudent.finalExamScore < 0 ? '-' : activeStudent.correctCount}
                      </p>
                    </div>
                    <div className="bg-red-50 rounded-xl p-3">
                      <span className="text-red-700 font-medium">Yanlış</span>
                      <p className="text-lg font-bold text-red-900">
                        {activeStudent.finalExamScore < 0 ? '-' : activeStudent.incorrectCount}
                      </p>
                    </div>
                    <div className="bg-gray-100 rounded-xl p-3">
                      <span className="text-gray-600 font-medium">Boş / Çift İşaret</span>
                      <p className="text-lg font-bold text-gray-900">
                        {activeStudent.finalExamScore < 0
                          ? '-'
                          : `${activeStudent.emptyCount} / ${activeStudent.multiMarkCount ?? 0}`}
                      </p>
                    </div>
                    <div className="bg-amber-50 rounded-xl p-3">
                      <span className="text-amber-800 font-medium">Nihai Puan</span>
                      <p className="text-lg font-bold text-gray-900">
                        {activeStudent.finalExamScore < 0
                          ? '-1 (Girmedi)'
                          : activeStudent.finalExamScore}
                      </p>
                    </div>
                  </div>

                  <div className="flex flex-wrap gap-1.5 pt-1">
                    {activeStudent.answers.map((ans) => (
                      <div
                        key={ans.questionNumber}
                        className={`px-2 py-1 rounded-lg text-[11px] font-semibold border ${
                          ans.isEmpty
                            ? 'bg-gray-50 text-gray-500 border-gray-200'
                            : ans.isCorrect
                            ? 'bg-emerald-50 text-emerald-800 border-emerald-200'
                            : 'bg-red-50 text-red-800 border-red-200'
                        }`}
                      >
                        {isOpenEnded
                          ? `S${ans.questionNumber}: ${
                              ans.isEmpty ? 'Girmedi' : `${ans.earnedPoints} / ${ans.maxPoints} Puan`
                            }`
                          : `S${ans.questionNumber}: ${ans.givenAnswer} (${ans.correctOptions})`}
                      </div>
                    ))}
                  </div>
                </div>
              )}
            </div>
          </div>

          {/* Puan Dağılımı Grafiği */}
          <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-4">
            <h2 className="text-sm font-bold text-gray-900">Puan Dağılımı Grafiği</h2>
            <div className="h-64 w-full">
              <ResponsiveContainer width="100%" height="100%">
                <BarChart data={report.histogram}>
                  <CartesianGrid strokeDasharray="3 3" stroke="#f1f5f9" />
                  <XAxis dataKey="label" tick={{ fontSize: 11 }} />
                  <YAxis allowDecimals={false} tick={{ fontSize: 11 }} />
                  <Tooltip />
                  <Bar dataKey="count" name="Öğrenci Sayısı" fill="#F5C518" radius={[6, 6, 0, 0]} isAnimationActive={false} />
                </BarChart>
              </ResponsiveContainer>
            </div>
          </div>

          {/* Öğrenme Çıktısı Bazlı Başarı Analizi */}
          {report.learningOutcomes.length > 0 && (
            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-4">
              <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-1">
                <h2 className="text-sm font-bold text-gray-900">Öğrenme Çıktısı Bazlı Başarı Analizi</h2>
                <span className="text-[11px] text-gray-500">
                  Başarı oranı = çıktıyla eşleşen sorularda alınan puanın, o soruların toplam puanına oranı
                </span>
              </div>
              <div className="space-y-3">
                {report.learningOutcomes.map((lo, index) => {
                  const rate = Math.max(0, Math.min(100, lo.successRate));
                  // An outcome with no mapped questions was not measured; 0% would be misleading.
                  const measured = lo.mappedQuestionNumbers.length > 0;
                  const threshold = report.outcomeSuccessThreshold ?? 50;
                  const reached = lo.achieved ?? rate >= threshold;
                  const barColor = !measured
                    ? 'bg-gray-300'
                    : rate >= Math.max(70, threshold) ? 'bg-emerald-500' : reached ? 'bg-[#F5C518]' : 'bg-red-500';
                  const textColor = !measured
                    ? 'text-gray-400'
                    : rate >= Math.max(70, threshold) ? 'text-emerald-600' : reached ? 'text-[#E0B10F]' : 'text-red-600';
                  const mappedPoints =
                    lo.measuredPoints ??
                    report.questions
                      .filter((q) => lo.mappedQuestionNumbers.includes(q.questionNumber))
                      .reduce((sum, q) => sum + q.pointValue, 0);
                  const linkOf = (qNo: number) => lo.questionLinks?.find((l) => l.questionNumber === qNo);
                  return (
                    <div
                      key={lo.id}
                      className="border border-gray-100 rounded-xl p-4 bg-gray-50/40 flex flex-col md:flex-row md:items-center gap-4"
                    >
                      <div className="flex-1 min-w-0 space-y-2">
                        <div className="flex items-start gap-2">
                          <span className="shrink-0 px-2 py-0.5 rounded-md bg-gray-900 text-white text-[11px] font-bold">
                            Ö.Ç. {index + 1}
                          </span>
                          <p className="text-xs text-gray-800 leading-relaxed">{lo.description}</p>
                        </div>
                        <div className="w-full h-2 rounded-full bg-gray-200 overflow-hidden">
                          <div className={`h-full ${barColor}`} style={{ width: `${measured ? rate : 0}%` }} />
                        </div>
                        <div className="flex flex-wrap gap-1">
                          {lo.mappedQuestionNumbers.map((qNo) => (
                            <span
                              key={qNo}
                              className="px-1.5 py-0.5 rounded bg-white border border-gray-200 text-[10px] font-semibold text-gray-600"
                            >
                              S{qNo}
                              {linkOf(qNo) && linkOf(qNo)!.share < 100 && ` · %${Number(linkOf(qNo)!.share.toFixed(2))}`}
                              {linkOf(qNo)?.relation === 'Secondary' && ' · ikincil'}
                            </span>
                          ))}
                          <span className="text-[10px] text-gray-500 ml-1 self-center">
                            {lo.mappedQuestionNumbers.length} soru • {Number(mappedPoints.toFixed(2))} puan (soru puanı × pay)
                          </span>
                        </div>
                      </div>
                      <div className="md:w-28 text-center shrink-0">
                        <span className={`text-2xl font-extrabold ${textColor}`}>
                          {measured ? `%${rate.toFixed(0)}` : '—'}
                        </span>
                        <p className="text-[10px] text-gray-500">
                          {measured ? (reached ? `Ulaşıldı (eşik %${threshold})` : `Ulaşılamadı (eşik %${threshold})`) : 'Ölçülmedi / Yetersiz veri'}
                        </p>
                      </div>
                    </div>
                  );
                })}
              </div>
            </div>
          )}
          {(!isOpenEnded || report.learningOutcomes.length === 0) && (
          /* Soru Bazlı Başarı Analizi */
          <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-4">
            <h2 className="text-sm font-bold text-gray-900">Soru Bazlı Başarı Analizi</h2>
            <p className="text-[11px] text-gray-500">
              p: güçlük indeksi (sorudan alınan puan oranı; 0,30 altı zor, 0,80 üstü kolay). D: ayırt edicilik (en yüksek ve en düşük
              puanlı %27’lik grupların p farkı; 0,30 ve üstü iyi, 0,20 altı gözden geçirilmeli). En az 10 öğrenci gerekir.
            </p>
            <div className="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-5 gap-3">
              {report.questions.map((q) => (
                <div
                  key={q.questionNumber}
                  className="border border-gray-100 rounded-xl p-3 flex flex-col items-center text-center bg-gray-50/40"
                >
                  <span className="text-xs font-bold text-gray-800">Soru {q.questionNumber}</span>
                  <span className="text-lg font-extrabold text-[#E0B10F] my-1">
                    %{q.accuracyRate.toFixed(0)}
                  </span>
                  <span className="text-[11px] text-gray-500">
                    {isOpenEnded ? (
                      <>
                        Soru Puanı: <strong>{q.pointValue} Puan</strong>
                      </>
                    ) : (
                      <>
                        Doğru Şık: <strong>{q.correctOptions}</strong> ({q.correctCount} D /{' '}
                        {q.incorrectCount} Y / {q.emptyCount} B / {q.multiMarkCount ?? 0} Ç)
                      </>
                    )}
                  </span>
                  {q.difficultyIndex != null && (
                    <span className="text-[10px] text-gray-500 mt-1" title="Güçlük indeksi p ve ayırt edicilik D (üst/alt %27)">
                      p={q.difficultyIndex.toFixed(2)}
                      {q.discriminationIndex != null && ` · D=${q.discriminationIndex.toFixed(2)}`}
                    </span>
                  )}
                  {q.itemQuality && <span className="text-[10px] font-semibold text-gray-600">{q.itemQuality}</span>}
                </div>
              ))}
            </div>
          </div>
          )}

          {/* Şık Bazlı Seçenek Dağılımı (Sadece Çoktan Seçmeli Sınavda Gösterilir) */}
          {!isOpenEnded && (
            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-4">
              <h2 className="text-sm font-bold text-gray-900">Şık Bazlı Seçenek Dağılımı</h2>
              <div className="overflow-x-auto">
                <table className="w-full text-left text-xs">
                  <thead className="bg-gray-50 text-gray-600 uppercase">
                    <tr>
                      <th className="px-3 py-2.5">Soru</th>
                      <th className="px-3 py-2.5">Doğru Şık</th>
                      <th className="px-3 py-2.5">A</th>
                      <th className="px-3 py-2.5">B</th>
                      <th className="px-3 py-2.5">C</th>
                      <th className="px-3 py-2.5">D</th>
                      <th className="px-3 py-2.5">E</th>
                      <th className="px-3 py-2.5">Boş</th>
                      <th className="px-3 py-2.5">Çift İşaret</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-gray-100">
                    {report.questions.map((q) => (
                      <tr key={q.questionNumber}>
                        <td className="px-3 py-2 font-bold text-gray-900">S{q.questionNumber}</td>
                        <td className="px-3 py-2 font-semibold text-emerald-700">
                          {q.correctOptions}
                        </td>
                        {q.optionDistribution.map((opt) => (
                          <td
                            key={opt.option}
                            className={`px-3 py-2 ${
                              opt.isCorrect ? 'font-bold text-emerald-700 bg-emerald-50/50' : ''
                            }`}
                          >
                            %{opt.percentage.toFixed(0)} ({opt.count})
                          </td>
                        ))}
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}

          <ImprovementSuggestionsPanel examId={numericExamId} offeringId={numericOfferingId} />
          <SignatureBlock signers={signersFromStaff(offering?.staff)} className="hidden print:block" />
        </div>
      )}
    </AppLayout>
  );
};
