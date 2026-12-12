import React, { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, Save, Upload } from 'lucide-react';
import { extractErrorMessage } from '../../api/client';
import { assessmentApi, type DirectScoreRowDto } from '../../api/assessment';

interface Props {
  offeringId: number;
  componentId: number;
  componentName: string;
  canEdit: boolean;
  /** Bonus bileşeni için en yüksek puan (yoksa 100). */
  maxScore?: number;
}

/** Doğrudan not girişi: proje, ödev, uygulama ve kısa sınav bileşenleri (yönerge §3 bileşenler, proje puanı). */
export const DirectScoresPanel: React.FC<Props> = ({ offeringId, componentId, componentName, canEdit, maxScore = 100 }) => {
  const queryClient = useQueryClient();
  const queryKey = ['component-scores', offeringId, componentId];
  const { data, isLoading, error } = useQuery({
    queryKey,
    queryFn: () => assessmentApi.getScores(offeringId, componentId),
  });
  const [rows, setRows] = useState<DirectScoreRowDto[]>([]);
  const [reason, setReason] = useState('');
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const [newNo, setNewNo] = useState('');
  const [newName, setNewName] = useState('');

  useEffect(() => {
    if (data) setRows(data.rows);
  }, [data]);

  const onSaved = () => {
    queryClient.invalidateQueries({ queryKey });
    queryClient.invalidateQueries({ queryKey: ['plan-term-evaluation', offeringId] });
    queryClient.invalidateQueries({ queryKey: ['assessment-plan', offeringId] });
  };

  const save = useMutation({
    mutationFn: () =>
      assessmentApi.saveScores(
        offeringId,
        componentId,
        rows.map((r) => ({ studentNumber: r.studentNumber, fullName: r.fullName, score: r.score })),
        reason.trim(),
      ),
    onSuccess: () => {
      setMessage({ ok: true, text: 'Notlar kaydedildi.' });
      setReason('');
      onSaved();
    },
    onError: (err) => setMessage({ ok: false, text: extractErrorMessage(err, 'Notlar kaydedilemedi.') }),
  });

  const upload = useMutation({
    mutationFn: (file: File) => assessmentApi.uploadScores(offeringId, componentId, file),
    onSuccess: () => {
      setMessage({ ok: true, text: 'Excel dosyasındaki notlar yüklendi.' });
      onSaved();
    },
    onError: (err) => setMessage({ ok: false, text: extractErrorMessage(err, 'Dosya yüklenemedi.') }),
  });

  if (isLoading) return <p className="text-xs text-gray-500">Notlar yükleniyor…</p>;
  if (error) return <p role="alert" className="text-xs text-red-600">{extractErrorMessage(error)}</p>;

  const invalid = rows.some((r) => r.score !== null && (r.score < 0 || r.score > maxScore));

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="text-sm font-bold text-gray-900">{componentName} — not girişi (0–{maxScore})</h3>
        {canEdit && (
          <label className="px-3 py-1.5 rounded-xl border border-gray-200 text-xs font-semibold text-gray-700 hover:bg-gray-50 flex items-center gap-1.5 cursor-pointer">
            <Upload className="w-3.5 h-3.5" aria-hidden="true" />
            Excel'den yükle
            <input
              type="file"
              accept=".xlsx"
              className="sr-only"
              onChange={(e) => {
                const file = e.target.files?.[0];
                if (file) upload.mutate(file);
                e.target.value = '';
              }}
            />
          </label>
        )}
      </div>
      {rows.length === 0 && (
        <p className="text-xs text-gray-500">
          Henüz öğrenci yok. Bir sınavın öğrenci listesi yüklendiğinde öğrenciler burada listelenir; aşağıdan elle de ekleyebilirsiniz.
        </p>
      )}
      {rows.length > 0 && (
        <div className="overflow-x-auto rounded-xl border border-gray-100 max-h-96">
          <table className="w-full text-left text-xs">
            <thead className="bg-gray-50 text-gray-600 sticky top-0">
              <tr>
                <th className="px-3 py-2">Öğrenci No</th>
                <th className="px-3 py-2">Ad Soyad</th>
                <th className="px-3 py-2">Not</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((r, i) => (
                <tr key={r.studentNumber} className="border-t border-gray-100">
                  <td className="px-3 py-1.5 font-mono">{r.studentNumber}</td>
                  <td className="px-3 py-1.5">{r.fullName}</td>
                  <td className="px-3 py-1.5">
                    {canEdit ? (
                      <input
                        type="number"
                        min={0}
                        max={maxScore}
                        step="0.5"
                        aria-label={`${r.studentNumber} notu`}
                        value={r.score ?? ''}
                        placeholder="Girmedi"
                        onChange={(e) => {
                          const v = e.target.value === '' ? null : Number(e.target.value);
                          setRows(rows.map((x, j) => (j === i ? { ...x, score: v } : x)));
                        }}
                        className="w-24 px-2 py-1 rounded-lg border border-gray-200"
                      />
                    ) : (
                      (r.score ?? 'Girmedi')
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {canEdit && (
        <div className="space-y-2">
          <div className="flex flex-wrap items-end gap-2">
            <input
              aria-label="Yeni öğrenci numarası"
              placeholder="Öğrenci no"
              value={newNo}
              maxLength={20}
              onChange={(e) => setNewNo(e.target.value)}
              className="w-32 px-2 py-1 rounded-lg border border-gray-200 text-xs"
            />
            <input
              aria-label="Yeni öğrenci adı"
              placeholder="Ad Soyad"
              value={newName}
              onChange={(e) => setNewName(e.target.value)}
              className="w-48 px-2 py-1 rounded-lg border border-gray-200 text-xs"
            />
            <button
              type="button"
              disabled={!newNo.trim() || rows.some((r) => r.studentNumber === newNo.trim())}
              onClick={() => {
                setRows([...rows, { studentNumber: newNo.trim(), fullName: newName.trim(), score: null }]);
                setNewNo('');
                setNewName('');
              }}
              className="px-3 py-1 rounded-lg border border-gray-200 text-xs font-semibold flex items-center gap-1 disabled:opacity-40"
            >
              <Plus className="w-3.5 h-3.5" aria-hidden="true" /> Öğrenci ekle
            </button>
          </div>
          <input
            aria-label="Değişiklik gerekçesi"
            placeholder="Değişiklik gerekçesi (not değişikliklerinde denetim kaydına yazılır)"
            value={reason}
            maxLength={500}
            onChange={(e) => setReason(e.target.value)}
            className="w-full px-2 py-1.5 rounded-lg border border-gray-200 text-xs"
          />
          <button
            type="button"
            disabled={invalid || save.isPending}
            onClick={() => save.mutate()}
            className="px-4 py-2 rounded-xl bg-[#F5C518] text-gray-900 text-xs font-bold disabled:opacity-50 flex items-center gap-1.5"
          >
            <Save className="w-3.5 h-3.5" aria-hidden="true" /> {save.isPending ? 'Kaydediliyor…' : 'Notları kaydet'}
          </button>
        </div>
      )}
      {message && (
        <p role={message.ok ? 'status' : 'alert'} className={`text-xs ${message.ok ? 'text-emerald-700' : 'text-red-600'}`}>
          {message.text}
        </p>
      )}
    </div>
  );
};
