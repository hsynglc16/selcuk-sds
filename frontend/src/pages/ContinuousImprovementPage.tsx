import React, { useState } from 'react';
import { HelpTip } from '../components/HelpTip';
import { useParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ClipboardList, Library, Plus, TrendingDown, TrendingUp } from 'lucide-react';
import { AppLayout } from '../components/AppLayout';
import { extractErrorMessage } from '../api/client';
import {
  IMPROVEMENT_STATUS_LABELS,
  improvementApi,
  type ImprovementActionDto,
  type ImprovementActionStatus,
} from '../api/improvement';

const inputCls = 'w-full border border-gray-200 rounded-lg px-2.5 py-1.5 text-xs focus:outline-none focus:ring-2 focus:ring-[#F5C518]';
const pct = (v?: number | null) => (v == null ? '—' : `%${Number(v.toFixed(2))}`);

/**
 * Yönerge §5 "Sürekli iyileştirme ve soru bankası": MÜDEK measures with their effect in later terms, and the course
 * question bank with the past success of reused questions. Both are scoped to the course (course staff and managers).
 */
export const ContinuousImprovementPage: React.FC = () => {
  const { offeringId } = useParams<{ offeringId: string }>();
  const id = Number(offeringId);
  const [tab, setTab] = useState<'mudek' | 'bank'>('mudek');

  const { data: actions } = useQuery({
    queryKey: ['improvement-actions', id],
    queryFn: () => improvementApi.getActions(id),
    enabled: id > 0,
  });

  return (
    <AppLayout
      breadcrumbs={[
        { label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' },
        { label: actions ? `${actions.courseCode} — ${actions.courseName}` : 'Ders', to: `/offerings/${id}` },
        { label: 'Sürekli İyileştirme' },
      ]}
    >
      <div className="max-w-6xl mx-auto space-y-6">
        <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6">
          <h1 className="text-xl font-bold text-gray-900 flex items-center gap-2">
            Sürekli İyileştirme ve Soru Bankası
            <HelpTip text="Analiz sonuçlarına göre kararlaştırılan iyileştirme eylemlerini kaydedin ve izleyin; iyi çalışan soruları soru bankasında saklayın." />
          </h1>
          <p className="text-xs text-gray-500 mt-1">
            {actions ? `${actions.courseCode} — ${actions.courseName} · ${actions.termLabel}` : ''} · Kararlaştırılan
            önlemler ve sonraki dönemlerdeki etkileri (MÜDEK); tekrar kullanılan soruların geçmiş başarısı.
          </p>
          <div className="flex gap-2 mt-4" role="tablist">
            {(
              [
                ['mudek', 'MÜDEK Önlem Takibi', <ClipboardList key="m" className="w-4 h-4" aria-hidden="true" />],
                ['bank', 'Soru Bankası', <Library key="b" className="w-4 h-4" aria-hidden="true" />],
              ] as const
            ).map(([key, label, icon]) => (
              <button
                key={key}
                type="button"
                role="tab"
                aria-selected={tab === key}
                onClick={() => setTab(key)}
                className={`px-4 py-2 rounded-xl text-xs font-semibold flex items-center gap-1.5 ${
                  tab === key ? 'bg-[#F5C518] text-gray-900' : 'border border-gray-200 text-gray-600'
                }`}
              >
                {icon}
                {label}
              </button>
            ))}
          </div>
        </div>
        {tab === 'mudek' ? <MudekSection offeringId={id} /> : <QuestionBankSection offeringId={id} />}
      </div>
    </AppLayout>
  );
};

const MudekSection: React.FC<{ offeringId: number }> = ({ offeringId }) => {
  const queryClient = useQueryClient();
  const [error, setError] = useState<string | null>(null);
  const [form, setForm] = useState({ outcomeCode: '', finding: '', action: '' });
  const { data, isLoading } = useQuery({
    queryKey: ['improvement-actions', offeringId],
    queryFn: () => improvementApi.getActions(offeringId),
  });
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['improvement-actions', offeringId] });

  const baseline = data?.currentOutcomeRates.find((o) => o.code === form.outcomeCode)?.successRate ?? null;
  const create = useMutation({
    mutationFn: () =>
      improvementApi.createAction(offeringId, {
        outcomeCode: form.outcomeCode || null,
        finding: form.finding,
        action: form.action,
        baselineRate: baseline,
      }),
    onSuccess: () => {
      setForm({ outcomeCode: '', finding: '', action: '' });
      setError(null);
      refresh();
    },
    onError: (err) => setError(extractErrorMessage(err, 'Önlem kaydedilemedi.')),
  });

  return (
    <div className="space-y-6">
      <section className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-3">
        <h2 className="text-sm font-bold text-gray-900">Bu dönemin öğrenme çıktısı başarıları</h2>
        <p className="text-[11px] text-gray-500">Tamamlanan sınavlardaki çıktı başarılarının ortalaması; önlemin başlangıç değeri olarak kaydedilir.</p>
        <div className="grid grid-cols-2 md:grid-cols-4 gap-2">
          {(data?.currentOutcomeRates ?? []).map((o) => (
            <div key={o.code} className="border border-gray-100 rounded-lg p-2" title={o.description}>
              <p className="text-[10px] text-gray-500">{o.code}</p>
              <p className={`text-sm font-bold ${!o.measured ? 'text-gray-400' : (o.successRate ?? 0) < 50 ? 'text-red-600' : 'text-gray-900'}`}>
                {o.measured ? pct(o.successRate) : 'Ölçülmedi'}
              </p>
            </div>
          ))}
        </div>
      </section>

      <section className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-3">
        <h2 className="text-sm font-bold text-gray-900">Yeni önlem</h2>
        <div className="grid grid-cols-1 md:grid-cols-3 gap-3">
          <label className="text-xs space-y-1">
            <span className="font-semibold text-gray-700">Öğrenme çıktısı</span>
            <select
              className={inputCls}
              value={form.outcomeCode}
              onChange={(e) => setForm({ ...form, outcomeCode: e.target.value })}
            >
              <option value="">Ders geneli</option>
              {(data?.currentOutcomeRates ?? []).map((o) => (
                <option key={o.code} value={o.code}>
                  {o.code} ({o.measured ? pct(o.successRate) : 'ölçülmedi'})
                </option>
              ))}
            </select>
          </label>
          <label className="text-xs space-y-1 md:col-span-2">
            <span className="font-semibold text-gray-700">Bulgu</span>
            <input
              className={inputCls}
              value={form.finding}
              onChange={(e) => setForm({ ...form, finding: e.target.value })}
              placeholder="Ör. ÖÇ2 başarısı %42; S3'te öğrencilerin %45'i C şıkkını seçti."
            />
          </label>
          <label className="text-xs space-y-1 md:col-span-3">
            <span className="font-semibold text-gray-700">Kararlaştırılan önlem</span>
            <textarea
              className={inputCls}
              rows={2}
              value={form.action}
              onChange={(e) => setForm({ ...form, action: e.target.value })}
              placeholder="Ör. Ağaç yapılarına bir hafta daha ayrılacak, iki uygulama dersi eklenecek."
            />
          </label>
        </div>
        {error && (
          <p role="alert" className="text-xs text-red-600">
            {error}
          </p>
        )}
        <button
          type="button"
          disabled={form.finding.trim().length < 3 || form.action.trim().length < 3 || create.isPending}
          onClick={() => create.mutate()}
          className="px-4 py-2 rounded-xl bg-[#F5C518] text-xs font-bold flex items-center gap-1.5 disabled:opacity-50"
        >
          <Plus className="w-4 h-4" aria-hidden="true" /> Önlemi kaydet
        </button>
      </section>

      <section className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-3">
        <h2 className="text-sm font-bold text-gray-900">Önlemler ve etkileri (tüm dönemler)</h2>
        {isLoading ? (
          <p className="text-xs text-gray-500">Yükleniyor…</p>
        ) : (data?.actions ?? []).length === 0 ? (
          <p className="text-xs text-gray-500">Bu ders için kayıtlı önlem yok.</p>
        ) : (
          <ul className="space-y-3">
            {data!.actions.map((a) => (
              <ActionRow key={a.id} offeringId={offeringId} action={a} onSaved={refresh} />
            ))}
          </ul>
        )}
      </section>
    </div>
  );
};

const ActionRow: React.FC<{ offeringId: number; action: ImprovementActionDto; onSaved: () => void }> = ({
  offeringId,
  action: a,
  onSaved,
}) => {
  const [status, setStatus] = useState<ImprovementActionStatus>(a.status);
  const [effectNote, setEffectNote] = useState(a.effectNote ?? '');
  const [error, setError] = useState<string | null>(null);
  const save = useMutation({
    mutationFn: () =>
      improvementApi.updateAction(offeringId, a.id, { finding: a.finding, action: a.action, status, effectNote }),
    onSuccess: () => {
      setError(null);
      onSaved();
    },
    onError: (err) => setError(extractErrorMessage(err, 'Kaydedilemedi.')),
  });
  const dirty = status !== a.status || effectNote !== (a.effectNote ?? '');

  return (
    <li className="border border-gray-100 rounded-xl p-4 space-y-2">
      <div className="flex flex-wrap items-center gap-2 text-[10px]">
        <span className="px-2 py-0.5 rounded-full bg-gray-900 text-white font-semibold">{a.termLabel}</span>
        <span className="px-2 py-0.5 rounded-full bg-gray-50 border border-gray-200">{a.outcomeCode ?? 'Ders geneli'}</span>
        <span className="px-2 py-0.5 rounded-full bg-amber-50 border border-amber-200">Başlangıç: {pct(a.baselineRate)}</span>
        {a.sourceSuggestionId && <span className="px-2 py-0.5 rounded-full bg-indigo-50 border border-indigo-200">Yapay zekâ önerisinden</span>}
        {a.createdByName && <span className="text-gray-400">{a.createdByName}</span>}
      </div>
      <p className="text-xs text-gray-600">
        <span className="font-semibold text-gray-800">Bulgu:</span> {a.finding}
      </p>
      <p className="text-xs text-gray-800">
        <span className="font-semibold">Önlem:</span> {a.action}
      </p>
      {a.followUps.length > 0 && (
        <div className="flex flex-wrap gap-2">
          {a.followUps.map((f) => (
            <span key={f.offeringId} className="text-[11px] px-2 py-1 rounded-lg border border-gray-200 flex items-center gap-1">
              {f.termLabel}: {pct(f.successRate)}
              {f.change != null &&
                (f.change >= 0 ? (
                  <span className="text-emerald-700 flex items-center gap-0.5">
                    <TrendingUp className="w-3 h-3" aria-hidden="true" /> +{f.change}
                  </span>
                ) : (
                  <span className="text-red-600 flex items-center gap-0.5">
                    <TrendingDown className="w-3 h-3" aria-hidden="true" /> {f.change}
                  </span>
                ))}
            </span>
          ))}
        </div>
      )}
      {a.outcomeCode && a.followUps.length === 0 && (
        <p className="text-[11px] text-gray-400">Etki, dersin sonraki dönemlerinde bu çıktı ölçüldüğünde otomatik görünür.</p>
      )}
      <div className="flex flex-col md:flex-row gap-2 md:items-center">
        <select
          aria-label="Durum"
          value={status}
          onChange={(e) => setStatus(e.target.value as ImprovementActionStatus)}
          className="border border-gray-200 rounded-lg px-2 py-1 text-xs"
        >
          {(Object.keys(IMPROVEMENT_STATUS_LABELS) as ImprovementActionStatus[]).map((s) => (
            <option key={s} value={s}>
              {IMPROVEMENT_STATUS_LABELS[s]}
            </option>
          ))}
        </select>
        <input
          aria-label="Etki notu"
          value={effectNote}
          onChange={(e) => setEffectNote(e.target.value)}
          placeholder="Gözlenen etki / değerlendirme notu"
          className="flex-1 border border-gray-200 rounded-lg px-2 py-1 text-xs"
        />
        <button
          type="button"
          disabled={!dirty || save.isPending}
          onClick={() => save.mutate()}
          className="px-3 py-1 rounded-lg border border-gray-200 text-xs font-semibold disabled:opacity-50"
        >
          Kaydet
        </button>
      </div>
      {error && (
        <p role="alert" className="text-xs text-red-600">
          {error}
        </p>
      )}
    </li>
  );
};

const QuestionBankSection: React.FC<{ offeringId: number }> = ({ offeringId }) => {
  const queryClient = useQueryClient();
  const [error, setError] = useState<string | null>(null);
  const empty = { text: '', optionsText: '', correctAnswer: '', points: '', outcomeCodes: '', examId: '', questionNumber: '' };
  const [form, setForm] = useState(empty);
  const [usage, setUsage] = useState<Record<number, { examId: string; questionNumber: string }>>({});
  const { data, isLoading } = useQuery({
    queryKey: ['question-bank', offeringId],
    queryFn: () => improvementApi.getQuestionBank(offeringId),
  });
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['question-bank', offeringId] });
  const onError = (err: unknown) => setError(extractErrorMessage(err, 'İşlem tamamlanamadı.'));

  const create = useMutation({
    mutationFn: () =>
      improvementApi.createQuestion(offeringId, {
        text: form.text,
        optionsText: form.optionsText || null,
        correctAnswer: form.correctAnswer || null,
        points: form.points ? Number(form.points) : null,
        outcomeCodes: form.outcomeCodes || null,
        examId: form.examId ? Number(form.examId) : null,
        questionNumber: form.questionNumber ? Number(form.questionNumber) : null,
      }),
    onSuccess: () => {
      setForm(empty);
      setError(null);
      refresh();
    },
    onError,
  });
  const addUsage = useMutation({
    mutationFn: ({ itemId, examId, questionNumber }: { itemId: number; examId: number; questionNumber: number }) =>
      improvementApi.addUsage(offeringId, itemId, examId, questionNumber),
    onSuccess: () => {
      setError(null);
      refresh();
    },
    onError,
  });

  const exams = data?.offeringExams ?? [];
  return (
    <div className="space-y-6">
      <section className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-3">
        <h2 className="text-sm font-bold text-gray-900">Bankaya soru ekle</h2>
        <p className="text-[11px] text-gray-500">
          Soru bankası ders bazındadır; yalnızca bu dersin yetkilileri görür. Bir sınavdaki yerini seçerseniz başarısı o
          sınavın analizinden otomatik okunur.
        </p>
        <textarea
          aria-label="Soru metni"
          className={inputCls}
          rows={2}
          placeholder="Soru metni"
          value={form.text}
          onChange={(e) => setForm({ ...form, text: e.target.value })}
        />
        <div className="grid grid-cols-2 md:grid-cols-6 gap-2">
          <input aria-label="Şıklar" className={`${inputCls} md:col-span-2`} placeholder="Şıklar (isteğe bağlı)" value={form.optionsText} onChange={(e) => setForm({ ...form, optionsText: e.target.value })} />
          <input aria-label="Doğru cevap" className={inputCls} placeholder="Cevap (A)" value={form.correctAnswer} onChange={(e) => setForm({ ...form, correctAnswer: e.target.value })} />
          <input aria-label="Puan" type="number" className={inputCls} placeholder="Puan" value={form.points} onChange={(e) => setForm({ ...form, points: e.target.value })} />
          <input aria-label="Çıktılar" className={`${inputCls} md:col-span-2`} placeholder="Çıktılar (ÖÇ1, ÖÇ2)" value={form.outcomeCodes} onChange={(e) => setForm({ ...form, outcomeCodes: e.target.value })} />
          <select aria-label="Sınav" className={`${inputCls} md:col-span-2`} value={form.examId} onChange={(e) => setForm({ ...form, examId: e.target.value })}>
            <option value="">Sınav (isteğe bağlı)</option>
            {exams.map((e) => (
              <option key={e.examId} value={e.examId}>
                {e.label}
              </option>
            ))}
          </select>
          <input aria-label="Soru no" type="number" min={1} className={inputCls} placeholder="Soru no" value={form.questionNumber} onChange={(e) => setForm({ ...form, questionNumber: e.target.value })} />
        </div>
        {error && (
          <p role="alert" className="text-xs text-red-600">
            {error}
          </p>
        )}
        <button
          type="button"
          disabled={form.text.trim().length < 3 || create.isPending}
          onClick={() => create.mutate()}
          className="px-4 py-2 rounded-xl bg-[#F5C518] text-xs font-bold flex items-center gap-1.5 disabled:opacity-50"
        >
          <Plus className="w-4 h-4" aria-hidden="true" /> Bankaya ekle
        </button>
      </section>

      <section className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-3">
        <h2 className="text-sm font-bold text-gray-900">Sorular ve geçmiş başarıları</h2>
        {isLoading ? (
          <p className="text-xs text-gray-500">Yükleniyor…</p>
        ) : (data?.items ?? []).length === 0 ? (
          <p className="text-xs text-gray-500">Bankada soru yok.</p>
        ) : (
          <ul className="space-y-3">
            {data!.items.map((item) => {
              const u = usage[item.id] ?? { examId: '', questionNumber: '' };
              return (
                <li key={item.id} className="border border-gray-100 rounded-xl p-4 space-y-2">
                  <div className="flex justify-between gap-3">
                    <p className="text-xs text-gray-900">{item.text}</p>
                    <span className="shrink-0 text-sm font-bold text-gray-900" title="Kullanıldığı sınavlardaki ortalama başarı">
                      {pct(item.averageSuccessRate)}
                    </span>
                  </div>
                  <p className="text-[10px] text-gray-500">
                    {[item.optionsText, item.correctAnswer && `Cevap: ${item.correctAnswer}`, item.points != null && `${item.points} puan`, item.outcomeCodes]
                      .filter(Boolean)
                      .join(' · ')}
                  </p>
                  {item.usages.length > 0 && (
                    <table className="w-full text-[11px] border border-gray-100">
                      <thead className="bg-gray-50">
                        <tr>
                          <th className="px-2 py-1 text-left">Dönem</th>
                          <th className="px-2 py-1 text-left">Sınav</th>
                          <th className="px-2 py-1 text-left">Soru</th>
                          <th className="px-2 py-1 text-left">Başarı</th>
                          <th className="px-2 py-1 text-left">Katılım</th>
                        </tr>
                      </thead>
                      <tbody>
                        {item.usages.map((x) => (
                          <tr key={x.examId}>
                            <td className="px-2 py-1">{x.termLabel}</td>
                            <td className="px-2 py-1">{x.examLabel}</td>
                            <td className="px-2 py-1">S{x.questionNumber}</td>
                            <td className="px-2 py-1">{pct(x.successRate)}</td>
                            <td className="px-2 py-1">{x.participantCount}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  )}
                  <div className="flex flex-wrap items-center gap-2">
                    <select
                      aria-label="Kullanıldığı sınav"
                      value={u.examId}
                      onChange={(e) => setUsage({ ...usage, [item.id]: { ...u, examId: e.target.value } })}
                      className="border border-gray-200 rounded-lg px-2 py-1 text-xs"
                    >
                      <option value="">Bu dönemde kullanıldığı sınav</option>
                      {exams.map((e) => (
                        <option key={e.examId} value={e.examId}>
                          {e.label}
                        </option>
                      ))}
                    </select>
                    <input
                      aria-label="Kullanıldığı soru no"
                      type="number"
                      min={1}
                      value={u.questionNumber}
                      placeholder="Soru no"
                      onChange={(e) => setUsage({ ...usage, [item.id]: { ...u, questionNumber: e.target.value } })}
                      className="w-24 border border-gray-200 rounded-lg px-2 py-1 text-xs"
                    />
                    <button
                      type="button"
                      disabled={!u.examId || !u.questionNumber || addUsage.isPending}
                      onClick={() =>
                        addUsage.mutate({ itemId: item.id, examId: Number(u.examId), questionNumber: Number(u.questionNumber) })
                      }
                      className="px-3 py-1 rounded-lg border border-gray-200 text-xs font-semibold disabled:opacity-50"
                    >
                      Kullanım ekle
                    </button>
                  </div>
                </li>
              );
            })}
          </ul>
        )}
      </section>
    </div>
  );
};
