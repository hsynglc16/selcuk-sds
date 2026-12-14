import React from 'react';
import { useParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { Printer } from 'lucide-react';
import { AppLayout } from '../components/AppLayout';
import { SelcukLogo } from '../components/SelcukLogo';
import { OpticalAnswerSheet } from '../components/report/OpticalAnswerSheet';
import { SignatureBlock } from '../components/report/SignatureBlock';
import { examsApi, offeringsApi, extractErrorMessage } from '../api/client';
import { COMPONENT_TYPE_LABELS } from '../api/assessment';
import { TERM_SEASON_LABELS } from '../lib/access';
import { buildOpticalRows, hasOpticalForm } from '../lib/opticalSheet';
import { signersFromStaff } from '../lib/reportSigners';
import type { StudentQuestionAnswerDto } from '../types';

function resultLabel(a: StudentQuestionAnswerDto): string {
  if (a.isCancelled) return 'İptal';
  if (a.isOpenEnded || a.correctOptions === 'Klasik') return a.isEmpty ? 'Girmedi' : 'Klasik';
  if (a.isMultiMark) return 'Çift işaret';
  if (a.isEmpty) return 'Boş';
  return a.isCorrect ? 'Doğru' : 'Yanlış';
}

const fmt = (n: number) => Number(n.toFixed(2)).toLocaleString('tr-TR');

/**
 * Printable report of one student in one exam: result summary, optical form (test exams and the test part of
 * Mixed exams) and the per-question table, closed by the shared signature block. Contains only this student's data.
 */
export const StudentReportPage: React.FC = () => {
  const { examId: rawExamId, studentId: rawStudentId } = useParams<{ examId: string; studentId: string }>();
  const examId = Number(rawExamId);
  const studentId = Number(rawStudentId);
  const valid = Number.isFinite(examId) && examId > 0 && Number.isFinite(studentId) && studentId > 0;

  const { data: analysis, isLoading, error } = useQuery({
    queryKey: ['exam-analysis', examId, 'student', studentId],
    queryFn: () => examsApi.getAnalysis(examId, { studentId }),
    enabled: valid,
  });
  const { data: offering, isLoading: offeringLoading } = useQuery({
    queryKey: ['offering', analysis?.offeringId],
    queryFn: () => offeringsApi.get(analysis!.offeringId),
    enabled: !!analysis?.offeringId,
  });

  const student = analysis?.students.find((s) => s.studentId === studentId) ?? null;
  const absent = !!student && student.finalExamScore < 0;
  const showOptical = !!analysis && !!student && !absent && hasOpticalForm(analysis.evaluationType, student.answers);
  const opticalRows = showOptical && student ? buildOpticalRows(student.answers) : [];
  const isMixed = analysis?.evaluationType === 'Mixed';

  const header: { label: string; value: string }[] =
    analysis && student
      ? [
          { label: 'Akademik yıl', value: analysis.academicYear },
          ...(offering ? [{ label: 'Dönem', value: TERM_SEASON_LABELS[offering.season] }, { label: 'Bölüm', value: offering.departmentName }] : []),
          { label: 'Ders', value: `${analysis.courseCode} ${analysis.courseName}` },
          { label: 'Sınav türü', value: COMPONENT_TYPE_LABELS[analysis.examType] },
          { label: 'Öğrenci No', value: student.studentNumber },
          { label: 'Ad Soyad', value: student.fullName },
          { label: 'Kitapçık', value: student.bookletType || '—' },
          { label: 'Rapor tarihi', value: new Date().toLocaleString('tr-TR', { dateStyle: 'short', timeStyle: 'short' }) },
        ]
      : [];

  return (
    <AppLayout
      breadcrumbs={[
        { label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' },
        ...(analysis ? [{ label: 'Sınav analizi', to: `/offerings/${analysis.offeringId}/exams/${examId}/analysis` }] : []),
        { label: 'Öğrenci raporu' },
      ]}
    >
      <div className="max-w-5xl mx-auto space-y-4">
        <div className="flex justify-end print:hidden">
          <button
            type="button"
            onClick={() => window.print()}
            disabled={!student || offeringLoading}
            className="px-4 py-2 rounded-xl border border-gray-200 bg-white text-xs font-semibold flex items-center gap-1.5 hover:bg-gray-50 disabled:opacity-50"
          >
            <Printer className="w-4 h-4" aria-hidden="true" /> PDF olarak kaydet / Yazdır
          </button>
        </div>

        {!valid ? (
          <div role="alert" className="bg-amber-50 border border-amber-200 rounded-2xl p-8 text-center text-sm text-amber-900">
            Geçersiz öğrenci raporu bağlantısı.
          </div>
        ) : isLoading ? (
          <div className="bg-white rounded-2xl border border-gray-100 p-12 text-center text-sm text-gray-500">Rapor hazırlanıyor…</div>
        ) : error || !analysis ? (
          <div role="alert" className="bg-amber-50 border border-amber-200 rounded-2xl p-8 text-center text-sm text-amber-900">
            {extractErrorMessage(error, 'Rapor oluşturulamadı.')}
          </div>
        ) : !student ? (
          <div role="alert" className="bg-amber-50 border border-amber-200 rounded-2xl p-8 text-center text-sm text-amber-900">
            Öğrenci bu sınavda bulunamadı.
          </div>
        ) : (
          <article className="bg-white rounded-2xl shadow-sm border border-gray-100 p-8 space-y-6 print:shadow-none print:border-0 print:p-0">
            <header className="flex items-start gap-4 border-b border-gray-200 pb-4">
              <SelcukLogo size={56} />
              <div className="flex-1">
                <p className="text-xs text-gray-500">T.C. Selçuk Üniversitesi — Sınav Başarısı Analiz ve Değerlendirme Sistemi</p>
                <h1 className="text-xl font-bold text-gray-900">Öğrenci Sınav Raporu</h1>
                <dl className="mt-2 grid grid-cols-1 sm:grid-cols-2 gap-x-6 gap-y-0.5 text-xs">
                  {header.map((f) => (
                    <div key={f.label} className="flex gap-1.5">
                      <dt className="text-gray-500">{f.label}:</dt>
                      <dd className="font-semibold text-gray-900">{f.value || '—'}</dd>
                    </div>
                  ))}
                </dl>
              </div>
            </header>

            <section className="space-y-2 break-inside-avoid-page">
              <h2 className="text-sm font-bold text-gray-900 border-l-4 border-[#F5C518] pl-2" style={{ breakAfter: 'avoid' }}>Sonuç</h2>
              {absent ? (
                <p className="text-xs text-gray-700">Öğrenci sınava girmedi.</p>
              ) : (
                <dl className="grid grid-cols-2 sm:grid-cols-5 gap-2">
                  {[
                    { label: 'Sınav puanı', value: `${fmt(student.finalExamScore)} / ${fmt(analysis.maxScore)}` },
                    { label: 'Doğru', value: String(student.correctCount) },
                    { label: 'Yanlış', value: String(student.incorrectCount) },
                    { label: 'Boş', value: String(student.emptyCount) },
                    { label: 'Çift işaret', value: String(student.multiMarkCount ?? 0) },
                  ].map((f) => (
                    <div key={f.label} className="rounded-lg border border-gray-100 p-2">
                      <dt className="text-[10px] text-gray-500">{f.label}</dt>
                      <dd className="text-sm font-bold text-gray-900">{f.value}</dd>
                    </div>
                  ))}
                </dl>
              )}
            </section>

            {showOptical && (
              <section className="space-y-2">
                <h2 className="text-sm font-bold text-gray-900 border-l-4 border-[#F5C518] pl-2" style={{ breakAfter: 'avoid' }}>
                  Optik form{isMixed ? ' (test kısmı)' : ''}
                </h2>
                <OpticalAnswerSheet rows={opticalRows} bookletType={student.bookletType} />
              </section>
            )}

            {!absent && (
              <section className="space-y-2">
                <h2 className="text-sm font-bold text-gray-900 border-l-4 border-[#F5C518] pl-2" style={{ breakAfter: 'avoid' }}>Soru bazlı sonuçlar</h2>
                <table className="w-full text-left text-[11px] border border-gray-200">
                  <thead className="bg-[#F5C518]/30">
                    <tr>
                      {['Soru', 'Öğrencinin cevabı', 'Doğru cevap', 'Sonuç', 'Puan'].map((c) => (
                        <th key={c} className="px-2 py-1.5 border border-gray-200 font-semibold">
                          {c}
                        </th>
                      ))}
                    </tr>
                  </thead>
                  <tbody>
                    {student.answers.map((a) => {
                      const classic = a.isOpenEnded || a.correctOptions === 'Klasik';
                      return (
                        <tr key={a.questionNumber}>
                          <td className="px-2 py-1 border border-gray-200">S{a.questionNumber}</td>
                          <td className="px-2 py-1 border border-gray-200">{classic ? '—' : a.givenAnswer}</td>
                          <td className="px-2 py-1 border border-gray-200">{classic ? '—' : a.correctOptions}</td>
                          <td className="px-2 py-1 border border-gray-200">{resultLabel(a)}</td>
                          <td className="px-2 py-1 border border-gray-200">
                            {fmt(a.earnedPoints)} / {fmt(a.maxPoints)}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </section>
            )}

            <SignatureBlock signers={offering ? signersFromStaff(offering.staff) : null} />
          </article>
        )}
      </div>
    </AppLayout>
  );
};
