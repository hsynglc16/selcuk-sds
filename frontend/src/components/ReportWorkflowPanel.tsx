import React, { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { MessageSquareWarning, Save, Send, Sparkles } from 'lucide-react';
import { extractErrorMessage } from '../api/client';
import { courseReportsApi, REPORT_STATUS_LABELS, type CourseReportDto } from '../api/courseReports';

interface Props {
  offeringId: number;
  /** null = dönem sonu raporu */
  examId: number | null;
  /** Called after any change that alters the rendered report (evaluation text, sample counts, status). */
  onChanged?: () => void;
}

const statusClass: Record<CourseReportDto['status'], string> = {
  Draft: 'bg-gray-100 text-gray-700',
  Submitted: 'bg-emerald-100 text-emerald-700',
  RevisionRequested: 'bg-amber-100 text-amber-800',
};

/**
 * Rapor iş akışı (hoca geri bildirimi madde 6, 10, 11):
 * - Sınavın genel değerlendirmesi: yapay zekâ taslak üretir, öğretim elemanı düzenler veya kendisi yazar.
 * - Örnek kağıt sayıları: yüksek / orta / düşük başarı grubundan kaç öğrenci rapora girecek.
 * - "Bölüm Başkanlığına Gönder": rapor ancak bundan sonra bölüm başkanlığına görünür; başkan revizyon isteyebilir.
 */
export const ReportWorkflowPanel: React.FC<Props> = ({ offeringId, examId, onChanged }) => {
  const queryClient = useQueryClient();
  const queryKey = ['course-report', offeringId, examId];
  const { data: report, isLoading, error } = useQuery({ queryKey, queryFn: () => courseReportsApi.get(offeringId, examId) });
  const [text, setText] = useState('');
  const [counts, setCounts] = useState({ high: 2, middle: 2, low: 2 });
  const [note, setNote] = useState('');
  const [revisionNote, setRevisionNote] = useState('');
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);

  useEffect(() => {
    if (!report) return;
    setText(report.generalEvaluation ?? '');
    setCounts({ high: report.highSampleCount, middle: report.middleSampleCount, low: report.lowSampleCount });
  }, [report]);

  const done = (msg: string) => (res: CourseReportDto) => {
    queryClient.setQueryData(queryKey, res);
    queryClient.invalidateQueries({ queryKey: ['course-reports', offeringId] });
    setMessage({ ok: true, text: msg });
    onChanged?.();
  };
  const fail = (fallback: string) => (err: unknown) => setMessage({ ok: false, text: extractErrorMessage(err, fallback) });

  const save = useMutation({
    mutationFn: () =>
      courseReportsApi.update(offeringId, examId, {
        generalEvaluation: text.trim() || null,
        highSampleCount: counts.high,
        middleSampleCount: counts.middle,
        lowSampleCount: counts.low,
      }),
    onSuccess: done('Değerlendirme kaydedildi.'),
    onError: fail('Kaydedilemedi.'),
  });
  const aiDraft = useMutation({
    mutationFn: () => courseReportsApi.aiDraft(examId!),
    onSuccess: done('Yapay zekâ taslağı hazır. İnceleyip metne aktarabilir, düzenleyebilir veya tamamen kendi değerlendirmenizi yazabilirsiniz.'),
    onError: fail('Yapay zekâ taslağı alınamadı; değerlendirmeyi kendiniz yazabilirsiniz.'),
  });
  const submit = useMutation({
    mutationFn: () => courseReportsApi.submit(offeringId, examId, note),
    onSuccess: done('Rapor Bölüm Başkanlığına gönderildi.'),
    onError: fail('Rapor gönderilemedi.'),
  });
  const revision = useMutation({
    mutationFn: () => courseReportsApi.requestRevision(offeringId, examId, revisionNote),
    onSuccess: done('Revizyon isteği öğretim elemanına iletildi.'),
    onError: fail('Revizyon istenemedi.'),
  });

  if (isLoading) return <p className="text-xs text-gray-500 print:hidden">Rapor durumu yükleniyor…</p>;
  if (error || !report)
    return (
      <p role="alert" className="text-xs text-red-600 print:hidden">
        {extractErrorMessage(error, 'Rapor durumu yüklenemedi.')}
      </p>
    );

  const dirty =
    (report.generalEvaluation ?? '') !== text ||
    report.highSampleCount !== counts.high ||
    report.middleSampleCount !== counts.middle ||
    report.lowSampleCount !== counts.low;
  const isExam = examId !== null;

  return (
    <section className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-4 print:hidden" aria-label="Rapor durumu ve gönderim">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 className="text-sm font-bold text-gray-900">{report.title}: değerlendirme ve gönderim</h2>
        <span className={`px-2.5 py-1 rounded-full text-[11px] font-semibold ${statusClass[report.status]}`}>
          {REPORT_STATUS_LABELS[report.status]}
          {report.submittedAt && report.status === 'Submitted'
            ? ` — ${new Date(report.submittedAt).toLocaleString('tr-TR')}${report.submittedBy ? `, ${report.submittedBy}` : ''}`
            : ''}
        </span>
      </div>

      {report.status === 'Draft' && report.canEdit && (
        <p className="text-[11px] text-gray-500">
          Bu rapor şu an taslaktır ve yalnızca dersin öğretim elemanlarına görünür. İnceleyip düzeltmeleri tamamladıktan sonra
          “Bölüm Başkanlığına Gönder” ile resmî rapor olarak iletin.
        </p>
      )}
      {report.status === 'RevisionRequested' && (
        <div className="rounded-xl bg-amber-50 border border-amber-200 px-3 py-2 text-xs text-amber-900">
          <strong>Revizyon istendi</strong>
          {report.reviewedBy ? ` (${report.reviewedBy}` : ''}
          {report.reviewedAt ? `, ${new Date(report.reviewedAt).toLocaleString('tr-TR')})` : report.reviewedBy ? ')' : ''}: {report.reviewNote}
        </div>
      )}

      <div className="space-y-2">
        <label htmlFor={`eval-${examId ?? 'term'}`} className="text-xs font-semibold text-gray-800">
          {isExam ? 'Sınavın genel değerlendirmesi' : 'Dönem sonu değerlendirmesi'}
          <span className="font-normal text-gray-500">
            {isExam
              ? ' — genel başarı durumu, zorlanılan konular, başarılı ve eksik kalan öğrenme çıktıları, iyileştirme önerileri'
              : ' (isteğe bağlı)'}
          </span>
        </label>
        <textarea
          id={`eval-${examId ?? 'term'}`}
          value={text}
          onChange={(e) => setText(e.target.value)}
          readOnly={!report.canEdit}
          rows={10}
          maxLength={20000}
          className="w-full px-3 py-2 rounded-xl border border-gray-200 text-sm leading-relaxed"
          placeholder={report.canEdit ? 'Değerlendirmenizi yazın veya yapay zekâ taslağını aktarıp düzenleyin.' : ''}
        />
      </div>

      {isExam && report.canEdit && (
        <div className="rounded-xl border border-indigo-100 bg-indigo-50/50 p-3 space-y-2">
          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              disabled={aiDraft.isPending}
              onClick={() => aiDraft.mutate()}
              className="px-3 py-1.5 rounded-xl bg-indigo-600 text-white text-xs font-semibold disabled:opacity-50 flex items-center gap-1.5"
            >
              <Sparkles className="w-3.5 h-3.5" aria-hidden="true" /> {aiDraft.isPending ? 'Yapay zekâ yazıyor…' : 'Yapay zekâ ile taslak oluştur'}
            </button>
            <span className="text-[11px] text-gray-600">
              Yapay zekâ yalnızca öneri yapar; rapora sizin kaydettiğiniz metin girer. Yapay zekâya öğrenci adı veya numarası gönderilmez.
            </span>
          </div>
          {report.aiDraftEvaluation && (
            <div className="space-y-2">
              <p className="text-[11px] text-gray-500">
                Taslak ({report.aiModel}
                {report.aiGeneratedAt ? `, ${new Date(report.aiGeneratedAt).toLocaleString('tr-TR')}` : ''}):
              </p>
              <pre className="whitespace-pre-wrap text-xs bg-white rounded-lg border border-gray-100 p-3 max-h-60 overflow-auto">
                {report.aiDraftEvaluation}
              </pre>
              <div className="flex gap-2">
                <button
                  type="button"
                  onClick={() => setText(report.aiDraftEvaluation ?? '')}
                  className="px-3 py-1.5 rounded-xl border border-gray-200 bg-white text-xs font-semibold"
                >
                  Taslağı metne aktar (mevcut metnin yerine)
                </button>
                <button
                  type="button"
                  onClick={() => setText((t) => (t ? `${t}\n\n${report.aiDraftEvaluation}` : report.aiDraftEvaluation ?? ''))}
                  className="px-3 py-1.5 rounded-xl border border-gray-200 bg-white text-xs font-semibold"
                >
                  Metnin sonuna ekle
                </button>
              </div>
            </div>
          )}
        </div>
      )}

      {isExam && (
        <fieldset className="flex flex-wrap items-center gap-4 text-xs" disabled={!report.canEdit}>
          <legend className="font-semibold text-gray-800 mb-1">Rapora eklenecek örnek kağıt sayısı (her başarı grubundan)</legend>
          {(
            [
              ['high', 'Yüksek başarı'],
              ['middle', 'Orta başarı'],
              ['low', 'Düşük başarı'],
            ] as const
          ).map(([key, label]) => (
            <label key={key} className="flex items-center gap-2">
              {label}
              <input
                type="number"
                min={0}
                max={20}
                value={counts[key]}
                onChange={(e) => setCounts({ ...counts, [key]: Math.max(0, Math.min(20, Number(e.target.value) || 0)) })}
                className="w-16 px-2 py-1 rounded-lg border border-gray-200"
              />
            </label>
          ))}
          <span className="text-[11px] text-gray-500 basis-full">
            Yüksek: en yüksek puanlılar, düşük: en düşük puanlılar, orta: sınıf medyanına en yakın olanlar. Seçilen öğrencilerin
            cevapları, doğru/yanlışları ve puanları rapora eklenir; öğrenci numaraları kısmen gizlenir.
          </span>
        </fieldset>
      )}

      {report.canEdit && (
        <div className="flex flex-wrap items-center gap-2">
          <button
            type="button"
            disabled={!dirty || save.isPending}
            onClick={() => save.mutate()}
            className="px-4 py-2 rounded-xl border border-gray-200 text-xs font-bold disabled:opacity-50 flex items-center gap-1.5"
          >
            <Save className="w-3.5 h-3.5" aria-hidden="true" /> {save.isPending ? 'Kaydediliyor…' : 'Kaydet'}
          </button>
          {report.canSubmit ? (
            <>
            <input
              value={note}
              onChange={(e) => setNote(e.target.value)}
              maxLength={1000}
              placeholder="Bölüm başkanına not (isteğe bağlı)"
              aria-label="Bölüm başkanına not"
              className="flex-1 min-w-[12rem] px-3 py-2 rounded-xl border border-gray-200 text-xs"
            />
            <button
              type="button"
              disabled={dirty || submit.isPending || (isExam && !report.examCompleted)}
              title={
                dirty
                  ? 'Önce değişiklikleri kaydedin.'
                  : isExam && !report.examCompleted
                    ? 'Sınav sihirbazı tamamlanmadan rapor gönderilemez.'
                    : undefined
              }
              onClick={() => submit.mutate()}
              className="px-4 py-2 rounded-xl bg-[#F5C518] text-gray-900 text-xs font-bold disabled:opacity-50 flex items-center gap-1.5"
            >
              <Send className="w-3.5 h-3.5" aria-hidden="true" /> {submit.isPending ? 'Gönderiliyor…' : 'Bölüm Başkanlığına Gönder'}
            </button>
            </>
          ) : (
            <span className="text-[11px] text-gray-500">
              Raporu Bölüm Başkanlığına dersin sorumlu öğretim elemanı gönderir.
            </span>
          )}
        </div>
      )}

      {report.canReview && (
        <div className="rounded-xl border border-amber-200 bg-amber-50/50 p-3 space-y-2">
          <label htmlFor={`rev-${examId ?? 'term'}`} className="text-xs font-semibold text-gray-800">
            Revizyon iste (gerekçe zorunlu)
          </label>
          <textarea
            id={`rev-${examId ?? 'term'}`}
            value={revisionNote}
            onChange={(e) => setRevisionNote(e.target.value)}
            rows={2}
            maxLength={2000}
            className="w-full px-3 py-2 rounded-xl border border-gray-200 text-xs"
          />
          <button
            type="button"
            disabled={!revisionNote.trim() || revision.isPending}
            onClick={() => revision.mutate()}
            className="px-4 py-2 rounded-xl bg-amber-600 text-white text-xs font-bold disabled:opacity-50 flex items-center gap-1.5"
          >
            <MessageSquareWarning className="w-3.5 h-3.5" aria-hidden="true" /> Revizyon iste
          </button>
        </div>
      )}

      {message && (
        <p role="status" className={`text-xs ${message.ok ? 'text-emerald-700' : 'text-red-600'}`}>
          {message.text}
        </p>
      )}
    </section>
  );
};
