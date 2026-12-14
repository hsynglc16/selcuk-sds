import React, { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Card,
  SectionHeader,
  dangerButtonClass,
  primaryButtonClass,
  tdClass,
  thClass,
} from '../PanelShell';
import { TemporaryPasswordModal, type TemporaryPasswordInfo } from '../TemporaryPasswordModal';
import { extractErrorMessage, facultyAccountsApi } from '../../api/client';
import type { PasswordResetStatus } from '../../types';

const RESET_STATUS_LABELS: Record<PasswordResetStatus, string> = {
  Pending: 'Bekleyenler',
  Approved: 'Onaylananlar',
  Rejected: 'Reddedilenler',
};

/**
 * Dekanlık Paneli → Şifre Talepleri: bölüm başkanlarının (ve Dekanlık hesaplarının) şifre sıfırlama talepleri.
 * Diğer personelin talepleri kendi bölüm başkanına düşer ve Bölüm Paneli'nde işlenir.
 */
export const InstitutionalPasswordResetsSection: React.FC = () => {
  const queryClient = useQueryClient();
  const [status, setStatus] = useState<PasswordResetStatus>('Pending');
  const [error, setError] = useState<string | null>(null);
  const [tempPassword, setTempPassword] = useState<TemporaryPasswordInfo | null>(null);

  const { data: requests = [], isLoading } = useQuery({
    queryKey: ['faculty-password-resets', status],
    queryFn: () => facultyAccountsApi.listPasswordResets(status),
  });

  const approveMutation = useMutation({
    mutationFn: (id: number) => facultyAccountsApi.approvePasswordReset(id),
    onSuccess: (res) => {
      setError(null);
      queryClient.invalidateQueries({ queryKey: ['faculty-password-resets'] });
      approveMutation.reset();
      setTempPassword({
        fullName: res.request.userFullName,
        email: res.request.userEmail,
        password: res.temporaryPassword,
        expiresAt: res.expiresAt,
      });
    },
    onError: (err) => setError(extractErrorMessage(err, 'Talep onaylanamadı.')),
  });

  const rejectMutation = useMutation({
    mutationFn: (id: number) => facultyAccountsApi.rejectPasswordReset(id),
    onSuccess: () => {
      setError(null);
      queryClient.invalidateQueries({ queryKey: ['faculty-password-resets'] });
    },
    onError: (err) => setError(extractErrorMessage(err, 'Talep reddedilemedi.')),
  });

  return (
    <div>
      <SectionHeader
        title="Şifre Talepleri"
        description="Bölüm başkanlarının ve Dekanlık hesaplarının şifre sıfırlama talepleri. Diğer personelin talepleri kendi bölüm başkanına düşer."
      />
      <Alert kind="error" message={error} onClose={() => setError(null)} />

      <div className="mb-4 flex gap-1.5">
        {(Object.keys(RESET_STATUS_LABELS) as PasswordResetStatus[]).map((s) => (
          <button
            key={s}
            type="button"
            aria-pressed={status === s}
            onClick={() => setStatus(s)}
            className={`px-3.5 py-2 rounded-xl text-xs font-semibold border transition ${
              status === s ? 'bg-[#FFD600] border-[#E0B10F] text-gray-900' : 'bg-white border-gray-200 text-gray-700 hover:bg-gray-50'
            }`}
          >
            {RESET_STATUS_LABELS[s]}
          </button>
        ))}
      </div>

      <Card className="overflow-x-auto">
        <table className="w-full">
          <thead className="bg-gray-50/80 border-b border-gray-100">
            <tr>
              <th className={thClass}>Kullanıcı</th>
              <th className={thClass}>Talep Tarihi</th>
              <th className={thClass}>{status === 'Pending' ? 'İşlem' : 'İşleyen'}</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-gray-100">
            {isLoading && (
              <tr>
                <td className={tdClass} colSpan={3}>
                  Yükleniyor...
                </td>
              </tr>
            )}
            {!isLoading && requests.length === 0 && (
              <tr>
                <td className={`${tdClass} text-gray-500`} colSpan={3}>
                  Bu durumda talep yok.
                </td>
              </tr>
            )}
            {requests.map((r) => (
              <tr key={r.id}>
                <td className={tdClass}>
                  <div className="font-semibold">{r.userFullName}</div>
                  <div className="text-gray-500">
                    {r.userEmail} · {r.personnelId}
                  </div>
                </td>
                <td className={tdClass}>{new Date(r.requestDate).toLocaleString('tr-TR')}</td>
                <td className={tdClass}>
                  {r.status === 'Pending' ? (
                    <div className="flex gap-1.5">
                      <button
                        type="button"
                        disabled={approveMutation.isPending}
                        onClick={() => approveMutation.mutate(r.id)}
                        className={primaryButtonClass}
                      >
                        Onayla ve geçici şifre üret
                      </button>
                      <button
                        type="button"
                        disabled={rejectMutation.isPending}
                        onClick={() => rejectMutation.mutate(r.id)}
                        className={dangerButtonClass}
                      >
                        Reddet
                      </button>
                    </div>
                  ) : (
                    <span>
                      {r.processedByFullName ?? '—'}
                      {r.processedAt && ` · ${new Date(r.processedAt).toLocaleString('tr-TR')}`}
                    </span>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </Card>

      <TemporaryPasswordModal info={tempPassword} onClose={() => setTempPassword(null)} />
    </div>
  );
};
