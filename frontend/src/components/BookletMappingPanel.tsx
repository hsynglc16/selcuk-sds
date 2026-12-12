import React, { useEffect, useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CheckCircle2, RotateCcw, Save, Sparkles } from 'lucide-react';
import { examsApi, extractErrorMessage } from '../api/client';
import { aiApi } from '../api/ai';
import { IDENTITY_MAP, OPTION_LETTERS, suggestMapping, validateMapping, type BookletRow } from '../lib/bookletMapping';

interface Props {
  examId: number;
  canEdit: boolean;
  onConfirmed?: () => void;
}

/**
 * Kitapçık eşleştirme (hoca geri bildirimi madde 9): B, C... kitapçıklarındaki her sorunun A kitapçığındaki karşılığı
 * ve seçenek sırası. Yapay zekâ iki kitapçığın soru dosyasından öneri üretir veya öğretim elemanı elle girer;
 * son kontrol ve onay öğretim elemanınındır. Analizler A kitapçığı numarasına göre tek soru olarak birleştirilir.
 */
export const BookletMappingPanel: React.FC<Props> = ({ examId, canEdit, onConfirmed }) => {
  const queryClient = useQueryClient();
  const { data, isLoading, error } = useQuery({
    queryKey: ['booklet-mapping', examId],
    queryFn: () => examsApi.getBookletMapping(examId),
  });
  const [rows, setRows] = useState<BookletRow[]>([]);
  const [confirm, setConfirm] = useState(false);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const [aiBusy, setAiBusy] = useState(false);
  const [fileA, setFileA] = useState<File | null>(null);
  const [otherFiles, setOtherFiles] = useState<Record<string, File | null>>({});
  const [uncertain, setUncertain] = useState<Record<string, number[]>>({});

  useEffect(() => {
    if (data) {
      setRows(data.items.filter((i) => i.bookletType !== 'A'));
      setConfirm(false);
    }
  }, [data]);

  const booklets = useMemo(() => [...new Set(rows.map((r) => r.bookletType))].sort(), [rows]);
  const errors = data ? validateMapping(rows, data.questionCount) : [];

  const save = useMutation({
    mutationFn: () => examsApi.saveBookletMapping(examId, rows, confirm),
    onSuccess: (res) => {
      setMessage({ ok: true, text: res.confirmed ? 'Kitapçık eşleştirmesi kaydedildi ve onaylandı.' : 'Eşleştirme taslak olarak kaydedildi (onaylanmadı).' });
      queryClient.invalidateQueries({ queryKey: ['booklet-mapping', examId] });
      queryClient.invalidateQueries({ queryKey: ['exam', examId] });
      queryClient.invalidateQueries({ queryKey: ['answer-key', examId] });
      if (res.confirmed) onConfirmed?.();
    },
    onError: (err) => setMessage({ ok: false, text: extractErrorMessage(err, 'Eşleştirme kaydedilemedi.') }),
  });

  const update = (b: string, qNo: number, patch: Partial<BookletRow>) =>
    setRows(rows.map((r) => (r.bookletType === b && r.questionNumber === qNo ? { ...r, ...patch } : r)));

  const resetIdentity = (b: string) =>
    setRows(rows.map((r) => (r.bookletType === b ? { ...r, canonicalQuestionNumber: r.questionNumber, optionMap: IDENTITY_MAP } : r)));

  const runAi = async (b: string) => {
    const other = otherFiles[b];
    if (!fileA || !other || !data) {
      setMessage({ ok: false, text: `Öneri için A kitapçığı ve ${b} kitapçığı soru dosyalarını seçin.` });
      return;
    }
    setAiBusy(true);
    setMessage(null);
    try {
      const [pa, pb] = await Promise.all([aiApi.parseQuestionFile(examId, fileA), aiApi.parseQuestionFile(examId, other)]);
      const suggestion = suggestMapping(b, data.questionCount, pa.questions, pb.questions);
      setRows([...rows.filter((r) => r.bookletType !== b), ...suggestion.rows].sort((x, y) =>
        x.bookletType === y.bookletType ? x.questionNumber - y.questionNumber : x.bookletType.localeCompare(y.bookletType)));
      setUncertain({ ...uncertain, [b]: suggestion.uncertain });
      setConfirm(false);
      setMessage({
        ok: true,
        text:
          `${b} kitapçığı için yapay zekâ önerisi hazır (model: ${pb.model}). Kaydetmeden önce kontrol edin.` +
          (suggestion.uncertain.length ? ` Emin olunamayan sorular sarı ile işaretlendi: ${suggestion.uncertain.join(', ')}.` : ''),
      });
    } catch (err) {
      setMessage({ ok: false, text: extractErrorMessage(err, 'Yapay zekâ önerisi alınamadı; eşleştirmeyi elle girebilirsiniz.') });
    } finally {
      setAiBusy(false);
    }
  };

  if (isLoading) return <p className="text-xs text-gray-500">Kitapçık eşleştirmesi yükleniyor…</p>;
  if (error || !data) return <p role="alert" className="text-xs text-red-600">{extractErrorMessage(error, 'Kitapçık eşleştirmesi yüklenemedi.')}</p>;
  if (data.bookletCount <= 1) return null;

  const options = Array.from({ length: data.questionCount }, (_, i) => i + 1);

  return (
    <section className="rounded-2xl border border-amber-200 bg-amber-50/40 p-5 space-y-4" aria-label="Kitapçık eşleştirme">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h3 className="text-sm font-bold text-gray-900">Kitapçık Eşleştirme</h3>
          <p className="text-[11px] text-gray-600 max-w-3xl">
            Her kitapçık sorusunun A kitapçığındaki karşılığını ve seçenek sırasını belirleyin. Örneğin B kitapçığının 3. sorusu
            A kitapçığının 7. sorusuysa ve şıkları karışıksa, “Seçenek eşlemesi” sütununda B’nin A, B, C, D, E şıklarının A
            kitapçığındaki karşılıklarını seçin. Soru bazlı analiz ve öğrenme çıktısı raporu A kitapçığı numarasına göre
            birleştirilir. Puanlama her kitapçığın kendi cevap anahtarıyla yapılır.
          </p>
        </div>
        <span
          className={`px-2.5 py-1 rounded-full text-[11px] font-semibold ${data.confirmed ? 'bg-emerald-100 text-emerald-700' : 'bg-red-100 text-red-700'}`}
        >
          {data.confirmed
            ? `Onaylandı${data.confirmedBy ? ` — ${data.confirmedBy}` : ''}${data.confirmedAt ? `, ${new Date(data.confirmedAt).toLocaleString('tr-TR')}` : ''}`
            : 'Onay bekliyor: onaylanmadan puanlama başlatılamaz'}
        </span>
      </div>

      {canEdit && (
        <div className="flex flex-wrap items-center gap-3 text-xs">
          <label className="flex items-center gap-2">
            A kitapçığı soru dosyası:
            <input type="file" accept=".pdf,.docx" onChange={(e) => setFileA(e.target.files?.[0] ?? null)} aria-label="A kitapçığı soru dosyası" />
          </label>
        </div>
      )}

      {booklets.map((b) => (
        <div key={b} className="space-y-2">
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-sm font-bold text-gray-900">{b} kitapçığı</span>
            {canEdit && (
              <>
                <input
                  type="file"
                  accept=".pdf,.docx"
                  aria-label={`${b} kitapçığı soru dosyası`}
                  onChange={(e) => setOtherFiles({ ...otherFiles, [b]: e.target.files?.[0] ?? null })}
                  className="text-xs"
                />
                <button
                  type="button"
                  disabled={aiBusy}
                  onClick={() => runAi(b)}
                  className="px-3 py-1.5 rounded-xl bg-indigo-600 text-white text-xs font-semibold disabled:opacity-50 flex items-center gap-1.5"
                >
                  <Sparkles className="w-3.5 h-3.5" aria-hidden="true" /> {aiBusy ? 'Yapay zekâ çalışıyor…' : 'Yapay zekâ ile öner'}
                </button>
                <button
                  type="button"
                  onClick={() => resetIdentity(b)}
                  className="px-3 py-1.5 rounded-xl border border-gray-200 bg-white text-xs font-semibold text-gray-700 flex items-center gap-1.5"
                >
                  <RotateCcw className="w-3.5 h-3.5" aria-hidden="true" /> Sıra ve şıklar A ile aynı
                </button>
              </>
            )}
          </div>
          <div className="overflow-x-auto max-h-80 rounded-xl border border-gray-100 bg-white">
            <table className="w-full text-left text-xs">
              <thead className="bg-gray-50 text-gray-600 sticky top-0">
                <tr>
                  <th className="px-3 py-2">{b} soru no</th>
                  <th className="px-3 py-2">A kitapçığındaki karşılığı</th>
                  {OPTION_LETTERS.map((l) => (
                    <th key={l} className="px-2 py-2 text-center">
                      {b}:{l} → A:?
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {rows
                  .filter((r) => r.bookletType === b)
                  .map((r) => (
                    <tr
                      key={r.questionNumber}
                      className={`border-t border-gray-100 ${uncertain[b]?.includes(r.questionNumber) ? 'bg-yellow-50' : ''}`}
                    >
                      <td className="px-3 py-1.5 font-semibold">{r.questionNumber}</td>
                      <td className="px-3 py-1.5">
                        <select
                          aria-label={`${b} ${r.questionNumber}. sorunun A karşılığı`}
                          disabled={!canEdit}
                          value={r.canonicalQuestionNumber}
                          onChange={(e) => update(b, r.questionNumber, { canonicalQuestionNumber: Number(e.target.value) })}
                          className="px-2 py-1 rounded-lg border border-gray-200"
                        >
                          {options.map((n) => (
                            <option key={n} value={n}>
                              A-{n}
                            </option>
                          ))}
                        </select>
                      </td>
                      {OPTION_LETTERS.map((l, idx) => (
                        <td key={l} className="px-2 py-1.5 text-center">
                          <select
                            aria-label={`${b} ${r.questionNumber}. soru ${l} şıkkının A karşılığı`}
                            disabled={!canEdit}
                            value={r.optionMap[idx] ?? l}
                            onChange={(e) => {
                              const chars = r.optionMap.split('');
                              chars[idx] = e.target.value;
                              update(b, r.questionNumber, { optionMap: chars.join('') });
                            }}
                            className="px-1 py-0.5 rounded border border-gray-200"
                          >
                            {OPTION_LETTERS.map((x) => (
                              <option key={x} value={x}>
                                {x}
                              </option>
                            ))}
                          </select>
                        </td>
                      ))}
                    </tr>
                  ))}
              </tbody>
            </table>
          </div>
        </div>
      ))}

      {errors.length > 0 && (
        <ul role="alert" className="text-xs text-red-600 list-disc pl-5">
          {errors.slice(0, 6).map((e) => (
            <li key={e}>{e}</li>
          ))}
        </ul>
      )}
      {message && (
        <p role="status" className={`text-xs ${message.ok ? 'text-emerald-700' : 'text-red-600'}`}>
          {message.text}
        </p>
      )}

      {canEdit && (
        <div className="flex flex-wrap items-center gap-3">
          <label className="flex items-center gap-2 text-xs font-semibold text-gray-800">
            <input type="checkbox" checked={confirm} onChange={(e) => setConfirm(e.target.checked)} />
            Eşleştirmeyi kontrol ettim, onaylıyorum
          </label>
          <button
            type="button"
            disabled={errors.length > 0 || save.isPending}
            onClick={() => save.mutate()}
            className="px-4 py-2 rounded-xl bg-[#F5C518] text-gray-900 text-xs font-bold disabled:opacity-50 flex items-center gap-1.5"
          >
            {confirm ? <CheckCircle2 className="w-3.5 h-3.5" aria-hidden="true" /> : <Save className="w-3.5 h-3.5" aria-hidden="true" />}
            {save.isPending ? 'Kaydediliyor…' : confirm ? 'Kaydet ve onayla' : 'Taslak olarak kaydet'}
          </button>
        </div>
      )}
    </section>
  );
};
