import React, { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { KeyRound, Eye, EyeOff, AlertCircle, ShieldAlert } from 'lucide-react';
import { AppLayout } from '../components/AppLayout';
import { authApi, extractErrorMessage } from '../api/client';
import { useAuth } from '../context/AuthContext';

export const ChangePasswordPage: React.FC = () => {
  const { user, setSession } = useAuth();
  const navigate = useNavigate();

  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmNewPassword, setConfirmNewPassword] = useState('');
  const [showPasswords, setShowPasswords] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const isForced = user?.mustChangePassword === true;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);

    if (newPassword !== confirmNewPassword) {
      setError('Yeni şifre ve tekrarı eşleşmiyor.');
      return;
    }

    setLoading(true);
    try {
      // Forced change: the user just signed in with the temporary password, so it is not asked again.
      const response = isForced
        ? await authApi.setInitialPassword(newPassword, confirmNewPassword)
        : await authApi.changePassword(currentPassword, newPassword, confirmNewPassword);
      setSession(response);
      navigate('/dashboard', { replace: true });
    } catch (err) {
      setError(extractErrorMessage(err, 'Şifre değiştirilemedi.'));
    } finally {
      setLoading(false);
    }
  };

  return (
    <AppLayout
      breadcrumbs={[
        {
          label: 'Sınav Değerlendirme Sistemi',
          to: isForced ? undefined : '/dashboard',
        },
        { label: 'Şifre Değiştir' },
      ]}
    >
      <div className="max-w-lg mx-auto mt-4">
        <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-8">
          <div className="flex items-center gap-3 mb-4">
            <div className="w-11 h-11 rounded-xl bg-[#F5C518] flex items-center justify-center text-gray-900">
              <KeyRound className="w-5 h-5" />
            </div>
            <div>
              <h1 className="text-lg font-bold text-gray-900">Şifre Değiştir</h1>
              <p className="text-xs text-gray-500">
                Hesap güvenliğiniz için güçlü bir şifre belirleyin
              </p>
            </div>
          </div>

          {isForced && (
            <div className="mb-5 flex items-start gap-2.5 rounded-xl bg-amber-50 border border-amber-200 p-3.5 text-xs text-amber-900">
              <ShieldAlert className="w-4 h-4 shrink-0 mt-0.5 text-amber-600" />
              <span>
                <strong>Zorunlu Şifre Değişikliği:</strong> İlk girişiniz olduğu veya şifreniz
                yönetici tarafından sıfırlandığı için devam etmeden önce yeni bir şifre
                belirlemelisiniz. Mevcut şifreniz sorulmaz.
              </span>
            </div>
          )}

          {error && (
            <div className="mb-4 flex items-start gap-2.5 rounded-xl bg-red-50 border border-red-200 p-3.5 text-xs text-red-700">
              <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
              <span>{error}</span>
            </div>
          )}

          <form onSubmit={handleSubmit} className="space-y-4">
            {!isForced && (
              <div>
                <label htmlFor="current-password" className="block text-xs font-semibold text-gray-800 mb-1.5">
                  Mevcut Şifre
                </label>
                <input
                  id="current-password"
                  type={showPasswords ? 'text' : 'password'}
                  required
                  value={currentPassword}
                  onChange={(e) => setCurrentPassword(e.target.value)}
                  className="w-full rounded-xl bg-gray-50 border border-gray-200 px-4 py-2.5 text-sm focus:outline-none focus:ring-2 focus:ring-[#F5C518] focus:bg-white"
                />
              </div>
            )}

            <div>
              <label htmlFor="new-password" className="block text-xs font-semibold text-gray-800 mb-1.5">
                Yeni Şifre
              </label>
              <div className="relative">
                <input
                  id="new-password"
                  type={showPasswords ? 'text' : 'password'}
                  required
                  minLength={8}
                  value={newPassword}
                  onChange={(e) => setNewPassword(e.target.value)}
                  placeholder="En az 8 karakter, harf ve rakam"
                  className="w-full rounded-xl bg-gray-50 border border-gray-200 px-4 py-2.5 text-sm focus:outline-none focus:ring-2 focus:ring-[#F5C518] focus:bg-white"
                />
                <button
                  type="button"
                  aria-label={showPasswords ? 'Şifreleri gizle' : 'Şifreleri göster'}
                  onClick={() => setShowPasswords((p) => !p)}
                  className="absolute inset-y-0 right-0 px-3 text-gray-500 hover:text-gray-800"
                >
                  {showPasswords ? <Eye className="w-4 h-4" /> : <EyeOff className="w-4 h-4" />}
                </button>
              </div>
            </div>

            <div>
              <label htmlFor="confirm-password" className="block text-xs font-semibold text-gray-800 mb-1.5">
                Yeni Şifre (Tekrar)
              </label>
              <input
                id="confirm-password"
                type={showPasswords ? 'text' : 'password'}
                required
                minLength={8}
                value={confirmNewPassword}
                onChange={(e) => setConfirmNewPassword(e.target.value)}
                className="w-full rounded-xl bg-gray-50 border border-gray-200 px-4 py-2.5 text-sm focus:outline-none focus:ring-2 focus:ring-[#F5C518] focus:bg-white"
              />
            </div>

            <div className="flex items-center justify-end gap-3 pt-3">
              {!isForced && (
                <button
                  type="button"
                  onClick={() => navigate(-1)}
                  className="px-4 py-2.5 rounded-xl border border-gray-200 text-xs font-semibold text-gray-700 hover:bg-gray-50"
                >
                  Vazgeç
                </button>
              )}
              <button
                type="submit"
                disabled={loading}
                className="px-6 py-2.5 rounded-xl bg-[#F5C518] hover:bg-[#E0B10F] text-gray-900 font-semibold text-sm transition disabled:opacity-60"
              >
                {loading ? 'Kaydediliyor...' : 'Şifreyi Güncelle'}
              </button>
            </div>
          </form>
        </div>
      </div>
    </AppLayout>
  );
};
