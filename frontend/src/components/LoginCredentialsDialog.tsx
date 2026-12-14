import React from 'react';
import { useMutation, useQuery } from '@tanstack/react-query';
import { Download, Mail, Printer } from 'lucide-react';
import { Alert, Modal, primaryButtonClass, secondaryButtonClass } from './PanelShell';
import { extractErrorMessage, usersApi } from '../api/client';
import { saveBlob } from '../lib/download';
import { buildCredentialsCsv, buildCredentialsPrintHtml, listedCredentials } from '../lib/loginCredentials';
import type { UserDto } from '../types';

const STATUS_LABELS = { Emailed: 'E-postayla gönderildi', InList: 'Listede', Skipped: 'Atlandı' } as const;

/**
 * Bölüm Paneli → Kullanıcılar → "Giriş bilgisi gönder". Confirms, sends, then shows the outcome. Passwords returned
 * for the list live only in the mutation state and are dropped when the dialog closes.
 */
export const LoginCredentialsDialog: React.FC<{
  users: UserDto[];
  departmentName?: string | null;
  onClose: () => void;
  onSent: () => void;
}> = ({ users, departmentName, onClose, onSent }) => {
  const { data: delivery } = useQuery({ queryKey: ['credential-delivery'], queryFn: () => usersApi.credentialDelivery() });
  const send = useMutation({
    mutationFn: () => usersApi.sendLoginCredentials(users.map((u) => u.id)),
    onSuccess: () => onSent(),
  });

  const close = () => {
    send.reset();
    onClose();
  };

  const result = send.data;
  const listed = result ? listedCredentials(result.results) : [];
  const hours = delivery?.validHours ?? 48;

  const downloadCsv = () => {
    if (!result) return;
    const stamp = new Date().toISOString().slice(0, 10);
    saveBlob(new Blob([buildCredentialsCsv(result.results)], { type: 'text/csv;charset=utf-8' }), `giris-bilgileri-${stamp}.csv`);
  };

  const print = () => {
    if (!result) return;
    const win = window.open('', '_blank');
    if (!win) return;
    win.document.write(buildCredentialsPrintHtml(result.results, departmentName));
    win.document.close();
    win.focus();
    win.print();
  };

  return (
    <Modal title="Giriş bilgisi gönder" onClose={close}>
      {!result ? (
        <div className="space-y-3 text-sm text-gray-700">
          <p>
            <strong>{users.length}</strong> kişiye {hours} saat geçerli, yalnızca bir girişte kullanılabilen şifre
            üretilecek. <strong>Seçilen kişilerin mevcut şifreleri geçersiz olur.</strong> İlk girişte yeni şifre
            belirlemeleri istenir; mevcut şifre sorulmaz.
          </p>
          {delivery && (
            <p className="rounded-xl border border-amber-200 bg-amber-50 px-3 py-2 text-xs">
              {delivery.emailEnabled
                ? 'Şifreler kişilerin sistemde kayıtlı e-posta adreslerine gönderilecek. Adresi doğrulanmamış (personel rehberinde bulunamamış) kişilerin ve gönderilemeyenlerin şifreleri size liste olarak verilir.'
                : 'E-posta gönderimi yapılandırılmamış: şifreler size liste olarak verilecek; CSV veya PDF olarak indirip kişilere siz iletin.'}
            </p>
          )}
          <Alert kind="error" message={send.isError ? extractErrorMessage(send.error, 'Giriş bilgisi gönderilemedi.') : null} />
          <div className="flex justify-end gap-2 pt-1">
            <button type="button" onClick={close} className={secondaryButtonClass}>
              Vazgeç
            </button>
            <button type="button" disabled={send.isPending || !delivery} onClick={() => send.mutate()} className={primaryButtonClass}>
              <Mail className="w-4 h-4" />
              {send.isPending ? 'Gönderiliyor…' : 'Gönder'}
            </button>
          </div>
        </div>
      ) : (
        <div className="space-y-3 text-sm text-gray-700">
          <p role="status">
            {result.emailed} kişiye e-postayla gönderildi, {result.listed} kişi listede
            {result.skipped > 0 ? `, ${result.skipped} kişi atlandı` : ''}.
          </p>
          {listed.length > 0 && (
            <>
              <p className="rounded-xl border border-amber-200 bg-amber-50 px-3 py-2 text-xs">
                Listedeki şifreler yalnızca bu pencerede gösterilir. Pencereyi kapatmadan indirin ve kişilere güvenli
                yoldan iletin.
              </p>
              <div className="flex flex-wrap gap-2">
                <button type="button" onClick={downloadCsv} className={primaryButtonClass}>
                  <Download className="w-4 h-4" />
                  CSV indir
                </button>
                <button type="button" onClick={print} className={secondaryButtonClass}>
                  <Printer className="w-4 h-4" />
                  Yazdır / PDF
                </button>
              </div>
            </>
          )}
          <ul className="max-h-60 overflow-y-auto divide-y divide-gray-100 rounded-xl border border-gray-100 text-xs">
            {result.results.map((r) => (
              <li key={r.userId} className="px-3 py-2">
                <div className="flex justify-between gap-2">
                  <span className="font-semibold">{r.fullName}</span>
                  <span>{STATUS_LABELS[r.status]}</span>
                </div>
                {r.temporaryPassword && <div className="font-mono text-gray-900">{r.temporaryPassword}</div>}
                {r.reason && <div className="text-gray-500">{r.reason}</div>}
              </li>
            ))}
          </ul>
          <div className="flex justify-end pt-1">
            <button type="button" onClick={close} className={secondaryButtonClass}>
              Kapat
            </button>
          </div>
        </div>
      )}
    </Modal>
  );
};
