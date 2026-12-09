import React, { useState } from 'react';
import { AlertTriangle, Bot, Upload } from 'lucide-react';
import { aiApi, type ParseQuestionFileResponse, type ParsedQuestionDto } from '../../api/ai';
import { extractErrorMessage } from '../../api/client';

interface Props {
  examId: number;
  /** Writes the reviewed draft into the active booklet; the key is final only after "Cevap anahtarını kaydet". */
  onApply: (questions: ParsedQuestionDto[]) => void;
}

/**
 * Yönerge §3 "Cevap anahtarı": AI parses a PDF/Word question file into a draft. Unreadable questions are flagged,
 * never invented; the instructor reviews and corrects the draft before saving.
 */
export const AiAnswerKeyImport: React.FC<Props> = ({ examId, onApply }) => {
  const [file, setFile] = useState<File | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [draft, setDraft] = useState<ParseQuestionFileResponse | null>(null);
  const [applied, setApplied] = useState(false);

  const parse = async () => {
    if (!file) return;
    setBusy(true);
    setError(null);
    setApplied(false);
    try {
      setDraft(await aiApi.parseQuestionFile(examId, file));
    } catch (err) {
      setError(extractErrorMessage(err, 'Soru dosyası ayrıştırılamadı.'));
    } finally {
      setBusy(false);
    }
  };

  const updateAnswer = (n: number, answer: string) =>
    setDraft((d) =>
      d ? { ...d, questions: d.questions.map((q) => (q.number === n ? { ...q, answer: answer.toUpperCase() } : q)) } : d
    );

  const unreadable = draft?.questions.filter((q) => q.unreadable || !q.answer) ?? [];

  return (
    <div className="border border-indigo-200 bg-indigo-50/50 rounded-xl p-4 space-y-3">
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
        <div className="flex items-center gap-2 text-xs font-semibold text-gray-900">
          <Bot className="w-4 h-4 text-indigo-600" aria-hidden="true" />
          <span>Soru dosyasından yapay zekâ ile anahtar çıkar (PDF / Word)</span>
        </div>
        <div className="flex items-center gap-2">
          <label className="px-3 py-1.5 rounded-lg border border-gray-200 bg-white text-xs cursor-pointer flex items-center gap-1.5">
            <Upload className="w-3.5 h-3.5" aria-hidden="true" />
            <span className="max-w-[180px] truncate">{file ? file.name : 'Dosya seç'}</span>
            <input
              type="file"
              accept=".pdf,.docx,application/pdf,application/vnd.openxmlformats-officedocument.wordprocessingml.document"
              className="sr-only"
              onChange={(e) => setFile(e.target.files?.[0] ?? null)}
            />
          </label>
          <button
            type="button"
            disabled={!file || busy}
            onClick={parse}
            className="px-3 py-1.5 rounded-lg bg-indigo-600 text-white text-xs font-semibold disabled:opacity-50"
          >
            {busy ? 'Ayrıştırılıyor…' : 'Ayrıştır'}
          </button>
        </div>
      </div>
      <p className="text-[11px] text-gray-600">
        Yapay zekâ yalnızca taslak üretir. Okunamayan sorular boş bırakılır ve işaretlenir; anahtar siz
        &quot;Cevap anahtarını kaydet&quot; demeden kesinleşmez.
      </p>
      {error && (
        <p role="alert" className="text-xs text-red-600">
          {error}
        </p>
      )}

      {draft && (
        <div className="space-y-2">
          <p className="text-[11px] text-gray-500">
            {draft.fileName} · Model: {draft.model}
            {draft.modelVersion ? ` (${draft.modelVersion})` : ''} · {draft.questions.length} soru
          </p>
          {draft.warnings.map((w) => (
            <p key={w} className="text-[11px] text-amber-800 flex gap-1">
              <AlertTriangle className="w-3.5 h-3.5 shrink-0" aria-hidden="true" /> {w}
            </p>
          ))}
          {unreadable.length > 0 && (
            <p role="status" className="text-[11px] text-amber-800 font-semibold">
              Okunamayan / cevabı belirtilmeyen sorular: {unreadable.map((q) => `S${q.number}`).join(', ')} — elle girin.
            </p>
          )}
          <div className="max-h-72 overflow-auto border border-gray-200 rounded-lg bg-white">
            <table className="w-full text-[11px]">
              <thead className="bg-gray-50 sticky top-0">
                <tr>
                  <th className="px-2 py-1 text-left">Soru</th>
                  <th className="px-2 py-1 text-left">Metin</th>
                  <th className="px-2 py-1 text-left">Cevap (düzeltilebilir)</th>
                  <th className="px-2 py-1 text-left">Puan</th>
                </tr>
              </thead>
              <tbody>
                {draft.questions.map((q) => (
                  <tr key={q.number} className={q.unreadable || !q.answer ? 'bg-amber-50' : ''}>
                    <td className="px-2 py-1 font-semibold">S{q.number}</td>
                    <td className="px-2 py-1 text-gray-700 max-w-md">
                      <span className="line-clamp-2">{q.text || '—'}</span>
                      {q.note && <span className="block text-amber-700">{q.note}</span>}
                    </td>
                    <td className="px-2 py-1">
                      <input
                        aria-label={`S${q.number} cevabı`}
                        value={q.answer ?? ''}
                        onChange={(e) => updateAnswer(q.number, e.target.value)}
                        className="w-16 px-1.5 py-0.5 border border-gray-200 rounded"
                      />
                    </td>
                    <td className="px-2 py-1">{q.points ?? '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div className="flex items-center gap-3">
            <button
              type="button"
              onClick={() => {
                onApply(draft.questions);
                setApplied(true);
              }}
              className="px-3 py-1.5 rounded-lg bg-[#F5C518] text-gray-900 text-xs font-bold"
            >
              Taslağı anahtara aktar
            </button>
            {applied && (
              <span role="status" className="text-[11px] text-green-700">
                Taslak aktarıldı. Kontrol edip &quot;Cevap anahtarını kaydet&quot; ile onaylayın.
              </span>
            )}
          </div>
        </div>
      )}
    </div>
  );
};
