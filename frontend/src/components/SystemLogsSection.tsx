import React, { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Card, SectionHeader, tdClass, thClass } from './PanelShell';
import { aiApi } from '../api/ai';

const fmt = (iso: string) => new Date(iso).toLocaleString('tr-TR');

/**
 * Dekanlık-only (yönerge §2 "işlem ve hata kayıtlarını izler", §4 "model ve sürümü kaydedilir"):
 * AI invocation log and server error log. Neither contains student names or scores.
 */
export const SystemLogsSection: React.FC = () => {
  const [tab, setTab] = useState<'ai' | 'errors'>('ai');
  const ai = useQuery({ queryKey: ['ai-invocations'], queryFn: () => aiApi.invocations(1), enabled: tab === 'ai' });
  const errors = useQuery({ queryKey: ['error-logs'], queryFn: () => aiApi.errorLogs(1), enabled: tab === 'errors' });

  return (
    <div className="mt-8">
      <SectionHeader title="Sistem Kayıtları" description="Yapay zekâ çağrıları (model ve sürüm) ve sunucu hata kayıtları." />
      <div className="flex gap-2 mb-3" role="tablist">
        {(
          [
            ['ai', 'Yapay zekâ çağrıları'],
            ['errors', 'Hata kayıtları'],
          ] as const
        ).map(([key, label]) => (
          <button
            key={key}
            type="button"
            role="tab"
            aria-selected={tab === key}
            onClick={() => setTab(key)}
            className={`px-4 py-2 rounded-xl text-xs font-semibold ${tab === key ? 'bg-[#F5C518] text-gray-900' : 'border border-gray-200 text-gray-600 bg-white'}`}
          >
            {label}
          </button>
        ))}
      </div>
      <Card className="overflow-x-auto">
        {tab === 'ai' ? (
          <table className="w-full text-left">
            <thead>
              <tr>
                <th className={thClass}>Zaman</th>
                <th className={thClass}>Kullanıcı</th>
                <th className={thClass}>İşlev</th>
                <th className={thClass}>Model / sürüm</th>
                <th className={thClass}>Girdi özeti (kimliksiz)</th>
                <th className={thClass}>Sonuç</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-gray-100">
              {(ai.data?.items ?? []).length === 0 && (
                <tr>
                  <td className={tdClass} colSpan={6}>
                    {ai.isLoading ? 'Yükleniyor...' : 'Kayıt yok.'}
                  </td>
                </tr>
              )}
              {(ai.data?.items ?? []).map((a) => (
                <tr key={a.id}>
                  <td className={tdClass}>{fmt(a.occurredAt)}</td>
                  <td className={tdClass}>{a.userName ?? '—'}</td>
                  <td className={tdClass}>
                    {a.feature}
                    {a.examId ? ` · sınav #${a.examId}` : ''}
                  </td>
                  <td className={tdClass}>
                    {a.model}
                    {a.modelVersion ? ` (${a.modelVersion})` : ''}
                  </td>
                  <td className={`${tdClass} max-w-xs truncate`} title={a.inputSummary}>
                    {a.inputSummary}
                  </td>
                  <td className={tdClass}>
                    {a.succeeded ? `Başarılı · ${a.durationMs} ms` : <span className="text-red-600">{a.errorMessage ?? 'Hata'}</span>}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        ) : (
          <table className="w-full text-left">
            <thead>
              <tr>
                <th className={thClass}>Zaman</th>
                <th className={thClass}>İstek</th>
                <th className={thClass}>Durum</th>
                <th className={thClass}>Hata</th>
                <th className={thClass}>İz no</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-gray-100">
              {(errors.data?.items ?? []).length === 0 && (
                <tr>
                  <td className={tdClass} colSpan={5}>
                    {errors.isLoading ? 'Yükleniyor...' : 'Kayıtlı sunucu hatası yok.'}
                  </td>
                </tr>
              )}
              {(errors.data?.items ?? []).map((e) => (
                <tr key={e.id}>
                  <td className={tdClass}>{fmt(e.occurredAt)}</td>
                  <td className={tdClass}>
                    {e.method} {e.path}
                  </td>
                  <td className={tdClass}>{e.statusCode}</td>
                  <td className={`${tdClass} max-w-md`}>
                    <span className="font-semibold">{e.exceptionType.split('.').pop()}</span>: {e.message}
                  </td>
                  <td className={`${tdClass} text-[10px] text-gray-400`}>{e.traceId}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </Card>
    </div>
  );
};
