import React, { useState } from 'react';
import { Copy, Check, KeyRound, X } from 'lucide-react';

export interface TemporaryPasswordInfo {
  fullName: string;
  email?: string;
  password: string;
  expiresAt: string;
}

interface TemporaryPasswordModalProps {
  info: TemporaryPasswordInfo | null;
  /** The caller must drop the password from its state here (and reset the mutation). */
  onClose: () => void;
}

/**
 * Shows a one-time temporary password exactly once (spec B.4). The password lives only in
 * the parent's local state; it is never cached or persisted, and closing the modal discards it.
 */
export const TemporaryPasswordModal: React.FC<TemporaryPasswordModalProps> = ({ info, onClose }) => {
  const [copied, setCopied] = useState(false);

  if (!info) return null;

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(info.password);
      setCopied(true);
    } catch {
      setCopied(false);
    }
  };

  const handleClose = () => {
    setCopied(false);
    onClose();
  };

  const expires = new Date(info.expiresAt).toLocaleString('tr-TR');

  return (
    <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="temp-password-title"
        className="bg-white rounded-2xl shadow-2xl border border-gray-100 max-w-md w-full p-6 relative"
      >
        <button
          type="button"
          aria-label="Kapat"
          onClick={handleClose}
          className="absolute top-4 right-4 text-gray-400 hover:text-gray-700"
        >
          <X className="w-5 h-5" />
        </button>

        <div className="flex items-center gap-3 mb-3">
          <div className="w-10 h-10 rounded-xl bg-[#F5C518] flex items-center justify-center text-gray-900">
            <KeyRound className="w-5 h-5" />
          </div>
          <h3 id="temp-password-title" className="text-base font-bold text-gray-900">
            Geçici Şifre
          </h3>
        </div>

        <p className="text-xs text-gray-600">
          <strong>{info.fullName}</strong>
          {info.email ? ` (${info.email})` : ''} için tek kullanımlık geçici şifre oluşturuldu. Bu şifre{' '}
          <strong>yalnızca şimdi</strong> gösterilir; pencereyi kapattıktan sonra tekrar görüntülenemez.
        </p>

        <div className="mt-4 flex items-center gap-2">
          <code
            data-testid="temporary-password"
            className="flex-1 rounded-xl border border-gray-200 bg-gray-50 px-4 py-3 text-base font-mono tracking-wider text-gray-900 select-all"
          >
            {info.password}
          </code>
          <button
            type="button"
            onClick={handleCopy}
            className="flex items-center gap-1.5 px-3.5 py-3 rounded-xl bg-[#FFD600] hover:bg-[#E0B10F] text-xs font-semibold text-gray-900"
          >
            {copied ? <Check className="w-4 h-4" /> : <Copy className="w-4 h-4" />}
            {copied ? 'Kopyalandı' : 'Kopyala'}
          </button>
        </div>

        <ul className="mt-4 space-y-1 text-[11px] text-gray-500 list-disc pl-4">
          <li>Geçerlilik: {expires} tarihine kadar (72 saat).</li>
          <li>Kullanıcı ilk girişte şifresini değiştirmek zorundadır.</li>
          <li>Şifreyi kullanıcıya güvenli bir kanaldan iletin.</li>
        </ul>

        <div className="mt-5 flex justify-end">
          <button
            type="button"
            onClick={handleClose}
            className="px-5 py-2.5 rounded-xl border border-gray-200 text-xs font-semibold text-gray-700 hover:bg-gray-50"
          >
            Şifreyi ilettim, kapat
          </button>
        </div>
      </div>
    </div>
  );
};
