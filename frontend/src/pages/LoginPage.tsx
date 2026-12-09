import React, { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Eye, EyeOff, X, CheckCircle2, AlertCircle } from 'lucide-react';
import { SelcukLogo } from '../components/SelcukLogo';
import { authApi, extractErrorMessage } from '../api/client';
import { SESSION_MESSAGE_STORAGE_KEY, useAuth } from '../context/AuthContext';

export const LoginPage: React.FC = () => {
  const navigate = useNavigate();
  const { setSession } = useAuth();

  const [email, setEmail] = useState('ogretim@selcuk.edu.tr');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(() => {
    const message = sessionStorage.getItem(SESSION_MESSAGE_STORAGE_KEY);
    if (message) sessionStorage.removeItem(SESSION_MESSAGE_STORAGE_KEY);
    return message;
  });

  // Şifremi Unuttum Modalı
  const [forgotModalOpen, setForgotModalOpen] = useState(false);
  const [forgotEmail, setForgotEmail] = useState('');
  const [forgotLoading, setForgotLoading] = useState(false);
  const [forgotSuccess, setForgotSuccess] = useState<string | null>(null);
  const [forgotError, setForgotError] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    setLoading(true);

    try {
      const response = await authApi.login(email.trim(), password);
      setSession(response);

      // The root route waits for the profile and picks the role's landing panel.
      navigate(response.mustChangePassword ? '/change-password' : '/', { replace: true });
    } catch (err) {
      setError(extractErrorMessage(err, 'E-posta veya şifre hatalı.'));
    } finally {
      setLoading(false);
    }
  };

  const handleForgotSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setForgotError(null);
    setForgotSuccess(null);
    setForgotLoading(true);

    try {
      const res = await authApi.forgotPassword(forgotEmail.trim());
      setForgotSuccess(res.message);
    } catch (err) {
      setForgotError(extractErrorMessage(err, 'Şifre sıfırlama talebi gönderilemedi.'));
    } finally {
      setForgotLoading(false);
    }
  };

  return (
    <div className="min-h-screen bg-[#F3F4F6] flex flex-col justify-between px-4 py-8">
      <div className="flex-1 flex items-center justify-center">
        {/* İki Sütunlu Giriş Kartı */}
        <div className="w-full max-w-[940px] min-h-[540px] bg-white rounded-3xl shadow-xl border border-gray-100 overflow-hidden grid grid-cols-1 md:grid-cols-2">
          {/* Sol Sütun: Diyagonal Sarı-Siyah Gradyan & Selçuk Üniversitesi Logosu */}
          <div
            className="relative flex flex-col items-center justify-center p-10 text-center select-none"
            style={{
              background:
                'linear-gradient(135deg, #32363F 0%, #9E8214 34%, #FFD900 50%, #9E7E08 64%, #080600 100%)',
            }}
          >
            <div className="bg-white rounded-full p-1.5 shadow-lg mb-5">
              <SelcukLogo size={118} />
            </div>
            <h1 className="text-white text-xl font-bold tracking-tight drop-shadow">
              Sınav Değerlendirme Sistemi
            </h1>
          </div>

          {/* Sağ Sütun: Giriş Yap Formu */}
          <div className="flex flex-col justify-center px-8 sm:px-12 py-10 bg-white">
            <h2 className="text-2xl font-bold text-gray-900">Giriş Yap</h2>
            <p className="mt-1.5 text-sm text-gray-500">
              Sisteme erişim için bilgilerinizi girin
            </p>

            {error && (
              <div className="mt-4 flex items-start gap-2.5 rounded-xl bg-red-50 border border-red-200 px-3.5 py-2.5 text-xs text-red-700">
                <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
                <span>{error}</span>
              </div>
            )}

            <form onSubmit={handleSubmit} className="mt-6 space-y-5">
              <div>
                <label className="block text-xs font-semibold text-gray-800 mb-2">
                  E-posta
                </label>
                <input
                  type="email"
                  required
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  placeholder="ornek@selcuk.edu.tr"
                  className="w-full rounded-xl bg-gray-50/70 border border-gray-200 px-4 py-3 text-sm text-gray-900 placeholder:text-gray-400 focus:outline-none focus:ring-2 focus:ring-[#F5C518] focus:bg-white transition"
                />
              </div>

              <div>
                <label className="block text-xs font-semibold text-gray-800 mb-2">
                  Şifre
                </label>
                <div className="relative">
                  <input
                    type={showPassword ? 'text' : 'password'}
                    required
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                    placeholder="••••••••"
                    className="w-full rounded-xl bg-gray-50/70 border border-gray-200 pl-4 pr-11 py-3 text-sm text-gray-900 placeholder:text-gray-400 focus:outline-none focus:ring-2 focus:ring-[#F5C518] focus:bg-white transition"
                  />
                  <button
                    type="button"
                    tabIndex={-1}
                    onClick={() => setShowPassword((prev) => !prev)}
                    className="absolute inset-y-0 right-0 px-3.5 flex items-center text-gray-500 hover:text-gray-800"
                    aria-label={showPassword ? 'Şifreyi gizle' : 'Şifreyi göster'}
                  >
                    {showPassword ? (
                      <Eye className="w-4 h-4" />
                    ) : (
                      <EyeOff className="w-4 h-4" />
                    )}
                  </button>
                </div>
              </div>

              <button
                type="submit"
                disabled={loading}
                className="w-full bg-[#FFD600] hover:bg-[#E0B10F] disabled:opacity-60 text-gray-900 font-semibold text-sm rounded-xl py-3.5 transition shadow-xs cursor-pointer"
              >
                {loading ? 'Giriş yapılıyor...' : 'Giriş Yap'}
              </button>
            </form>

            <div className="mt-5 text-center">
              <button
                type="button"
                onClick={() => {
                  setForgotEmail(email);
                  setForgotError(null);
                  setForgotSuccess(null);
                  setForgotModalOpen(true);
                }}
                className="text-xs font-semibold text-gray-600 hover:text-gray-900 transition cursor-pointer"
              >
                Şifremi Unuttum
              </button>
            </div>
          </div>
        </div>
      </div>

      {/* Alt Telif Bilgisi */}
      <footer className="text-center text-xs text-gray-500 pt-4">
        © 2025 Selçuk Üniversitesi. Tüm hakları saklıdır.
      </footer>

      {/* ŞİFREMİ UNUTTUM MODALI */}
      {forgotModalOpen && (
        <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
          <div className="bg-white rounded-2xl shadow-2xl border border-gray-100 max-w-md w-full p-6 relative">
            <button
              type="button"
              onClick={() => setForgotModalOpen(false)}
              className="absolute top-4 right-4 text-gray-400 hover:text-gray-700"
            >
              <X className="w-5 h-5" />
            </button>

            <h3 className="text-lg font-bold text-gray-900">Şifre Sıfırlama Talebi</h3>
            <p className="mt-1 text-xs text-gray-500">
              Kurumsal e-posta adresinizi girin. Talebiniz sistem yöneticisi tarafından onaylandığında
              şifreniz <span className="font-semibold text-gray-700">[kullanıcıAdı][personelId]*</span>{' '}
              formatına sıfırlanacaktır.
            </p>

            {forgotSuccess ? (
              <div className="mt-5 space-y-4">
                <div className="flex items-start gap-2.5 rounded-xl bg-emerald-50 border border-emerald-200 p-3.5 text-xs text-emerald-800">
                  <CheckCircle2 className="w-4 h-4 shrink-0 mt-0.5 text-emerald-600" />
                  <span>{forgotSuccess}</span>
                </div>
                <button
                  type="button"
                  onClick={() => setForgotModalOpen(false)}
                  className="w-full bg-[#F5C518] hover:bg-[#E0B10F] text-gray-900 font-semibold text-sm rounded-xl py-2.5"
                >
                  Tamam
                </button>
              </div>
            ) : (
              <form onSubmit={handleForgotSubmit} className="mt-5 space-y-4">
                {forgotError && (
                  <div className="rounded-xl bg-red-50 border border-red-200 p-3 text-xs text-red-700">
                    {forgotError}
                  </div>
                )}

                <div>
                  <label className="block text-xs font-semibold text-gray-700 mb-1.5">
                    Kurumsal E-posta Adresi
                  </label>
                  <input
                    type="email"
                    required
                    value={forgotEmail}
                    onChange={(e) => setForgotEmail(e.target.value)}
                    placeholder="ornek@selcuk.edu.tr"
                    className="w-full rounded-xl border border-gray-200 px-3.5 py-2.5 text-sm focus:outline-none focus:ring-2 focus:ring-[#F5C518]"
                  />
                </div>

                <div className="flex items-center justify-end gap-2.5 pt-2">
                  <button
                    type="button"
                    onClick={() => setForgotModalOpen(false)}
                    className="px-4 py-2.5 rounded-xl border border-gray-200 text-xs font-semibold text-gray-700 hover:bg-gray-50"
                  >
                    İptal
                  </button>
                  <button
                    type="submit"
                    disabled={forgotLoading}
                    className="px-5 py-2.5 rounded-xl bg-[#F5C518] hover:bg-[#E0B10F] text-xs font-semibold text-gray-900 disabled:opacity-60"
                  >
                    {forgotLoading ? 'Gönderiliyor...' : 'Talep Gönder'}
                  </button>
                </div>
              </form>
            )}
          </div>
        </div>
      )}
    </div>
  );
};
