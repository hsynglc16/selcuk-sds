import React, { useState, useRef, useEffect } from 'react';
import { Link, useNavigate, useLocation } from 'react-router-dom';
import { ChevronRight, KeyRound, LogOut, LayoutDashboard, Landmark, Building2, ScrollText, ArrowLeftRight } from 'lucide-react';
import { SelcukLogo } from './SelcukLogo';
import { useAuth } from '../context/AuthContext';
import { buildNavItems, hasManagementAccess, landingPath, type NavItem } from '../lib/access';
import type { BreadcrumbItem, MeProfileDto } from '../types';

const NAV_ICONS: Record<NavItem['key'], React.ReactNode> = {
  dashboard: <LayoutDashboard className="w-4 h-4 text-gray-500" />,
  faculty: <Landmark className="w-4 h-4 text-gray-500" />,
  department: <Building2 className="w-4 h-4 text-gray-500" />,
  audit: <ScrollText className="w-4 h-4 text-gray-500" />,
};

function initials(fullName: string | undefined): string {
  if (!fullName) return 'SU';
  const parts = fullName
    .split(/\s+/)
    .filter((p) => p.length > 0 && !p.endsWith('.'));
  const letters = parts.slice(0, 1).concat(parts.slice(-1)).map((p) => p[0]);
  return letters.join('').toLocaleUpperCase('tr-TR') || 'SU';
}

function roleBadges(profile: MeProfileDto | null): string[] {
  if (!profile) return [];
  const badges: string[] = [];
  if (profile.isFacultyManagement) badges.push('Dekanlık');
  for (const dept of profile.headOfDepartments) badges.push(`Bölüm Başkanı (${dept.code})`);
  if (profile.offerings.length > 0) badges.push('Öğretim Elemanı');
  return badges;
}

interface AppLayoutProps {
  children: React.ReactNode;
  breadcrumbs?: BreadcrumbItem[];
}

export const AppLayout: React.FC<AppLayoutProps> = ({ children, breadcrumbs }) => {
  const { user, profile, logout } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [menuOpen, setMenuOpen] = useState(false);
  const menuRef = useRef<HTMLDivElement>(null);

  const navItems = user?.mustChangePassword ? [] : buildNavItems(profile);
  const badges = roleBadges(profile);

  useEffect(() => {
    const handleClickOutside = (event: MouseEvent) => {
      if (menuRef.current && !menuRef.current.contains(event.target as Node)) {
        setMenuOpen(false);
      }
    };
    document.addEventListener('mousedown', handleClickOutside);
    return () => document.removeEventListener('mousedown', handleClickOutside);
  }, []);

  const handleLogout = () => {
    setMenuOpen(false);
    logout();
    navigate('/login', { replace: true });
  };

  const homePath = '/dashboard';

  // One person can be Dekanlık / department head and an instructor at the same time:
  // management users land on their panel and switch to their own courses from here.
  const isManagement = !user?.mustChangePassword && hasManagementAccess(profile);
  const onManagementPage = ['/faculty', '/department', '/audit-logs'].some((p) =>
    location.pathname.startsWith(p),
  );
  const switchTarget = onManagementPage
    ? { to: '/dashboard', label: 'Öğretim Elemanı Görünümü' }
    : { to: landingPath(profile), label: 'Yönetim Paneline Dön' };

  return (
    <div className="min-h-screen bg-[#F8F9FA] text-gray-900 flex flex-col">
      {/* ÜST BAR (NAVBAR) */}
      <header className="bg-white border-b border-gray-200 py-3.5 sticky top-0 z-30 print:hidden">
        <div className="max-w-[1600px] w-full px-4 sm:px-6 lg:px-8 mx-auto flex items-center justify-between gap-4">
          {/* Sol: Selçuk Üniversitesi Logosu + Başlık */}
          <Link to={homePath} className="flex items-center gap-3.5 group">
            <SelcukLogo size={42} />
            <div>
              <div className="text-[15px] font-medium text-gray-800 leading-snug group-hover:text-gray-900">
                Sınav Değerlendirme Sistemi
              </div>
              <div className="text-xs text-gray-500 leading-tight">Selçuk Üniversitesi</div>
            </div>
          </Link>

          {/* Sağ: Admin Yönetimi Butonu + Kullanıcı Açılır Menüsü */}
          <div className="flex items-center gap-4">
            {isManagement && (
              <Link
                to={switchTarget.to}
                className="flex items-center gap-2 px-3.5 py-2 rounded-xl text-sm font-semibold bg-[#F5C518] text-gray-900 hover:bg-[#E0B10F] transition focus:outline-none focus-visible:ring-2 focus-visible:ring-gray-900"
              >
                <ArrowLeftRight className="w-4 h-4" aria-hidden="true" />
                <span>{switchTarget.label}</span>
              </Link>
            )}
            {navItems.length > 1 && (
              <nav aria-label="Ana menü" className="hidden md:flex items-center gap-1.5">
                {navItems.map((item) => {
                  const active =
                    location.pathname === item.to ||
                    (item.key === 'dashboard' && location.pathname.startsWith('/offerings'));
                  return (
                    <Link
                      key={item.key}
                      to={item.to}
                      aria-current={active ? 'page' : undefined}
                      className={`flex items-center gap-2 px-3.5 py-2 rounded-xl text-sm font-medium transition ${
                        active
                          ? 'bg-amber-50 border border-amber-200 text-gray-900'
                          : 'border border-transparent text-gray-600 hover:bg-gray-50 hover:text-gray-900'
                      }`}
                    >
                      {NAV_ICONS[item.key]}
                      <span>{item.label}</span>
                    </Link>
                  );
                })}
              </nav>
            )}

            {/* Kullanıcı Avatar & Dropdown */}
            <div className="relative" ref={menuRef}>
              <button
                type="button"
                onClick={() => setMenuOpen((prev) => !prev)}
                className="flex items-center gap-2.5 py-1 px-2 rounded-xl hover:bg-gray-50 transition"
              >
                <div className="w-9 h-9 rounded-full bg-[#F5C518] text-gray-900 font-bold text-xs flex items-center justify-center shadow-2xs">
                  {initials(user?.fullName)}
                </div>
                <span className="text-sm font-medium text-gray-800 hidden sm:inline">
                  {user?.fullName}
                </span>
                <span className="text-xs text-gray-600">▾</span>
              </button>

              {menuOpen && (
                <div className="absolute right-0 mt-2 w-60 bg-white rounded-2xl shadow-lg border border-gray-100 py-2 z-50">
                  <div className="px-4 py-2.5 border-b border-gray-100">
                    <div className="text-sm font-semibold text-gray-900 truncate">
                      {user?.fullName}
                    </div>
                    <div className="text-xs text-gray-500 truncate">{user?.email}</div>
                    {badges.length > 0 && (
                      <div className="mt-1.5 flex flex-wrap gap-1">
                        {badges.map((badge) => (
                          <span
                            key={badge}
                            className="inline-block px-2 py-0.5 text-[11px] font-medium bg-amber-50 text-amber-800 rounded-md border border-amber-200"
                          >
                            {badge}
                          </span>
                        ))}
                      </div>
                    )}
                  </div>

                  {navItems.map((item) => (
                    <button
                      key={item.key}
                      type="button"
                      onClick={() => {
                        setMenuOpen(false);
                        navigate(item.to);
                      }}
                      className="w-full px-4 py-2.5 text-left text-sm text-gray-700 hover:bg-gray-50 flex items-center gap-2.5"
                    >
                      {NAV_ICONS[item.key]}
                      <span>{item.label}</span>
                    </button>
                  ))}

                  <button
                    type="button"
                    onClick={() => {
                      setMenuOpen(false);
                      navigate('/change-password');
                    }}
                    className="w-full px-4 py-2.5 text-left text-sm text-gray-700 hover:bg-gray-50 flex items-center gap-2.5"
                  >
                    <KeyRound className="w-4 h-4 text-gray-500" />
                    <span>Şifre Değiştir</span>
                  </button>

                  <div className="my-1 border-t border-gray-100" />

                  <button
                    type="button"
                    onClick={handleLogout}
                    className="w-full px-4 py-2.5 text-left text-sm text-red-600 hover:bg-red-50 flex items-center gap-2.5 font-medium"
                  >
                    <LogOut className="w-4 h-4" />
                    <span>Çıkış Yap</span>
                  </button>
                </div>
              )}
            </div>
          </div>
        </div>
      </header>

      {/* BREADCRUMB BARI */}
      {breadcrumbs && breadcrumbs.length > 0 && (
        <nav
          aria-label="Breadcrumb"
          className="bg-white border-b border-gray-200/80 py-3 print:hidden"
        >
          <div className="max-w-[1600px] w-full px-4 sm:px-6 lg:px-8 mx-auto flex items-center flex-wrap gap-2 text-sm">
            {breadcrumbs.map((item, idx) => {
              const isLast = idx === breadcrumbs.length - 1;
              return (
                <React.Fragment key={`${item.label}-${idx}`}>
                  {idx > 0 && <ChevronRight className="w-4 h-4 text-gray-400 shrink-0" />}
                  {item.to && !isLast ? (
                    <Link
                      to={item.to}
                      className="text-gray-500 hover:text-gray-800 transition font-normal"
                    >
                      {item.label}
                    </Link>
                  ) : (
                    <span className={isLast ? 'text-gray-900 font-medium' : 'text-gray-500'}>
                      {item.label}
                    </span>
                  )}
                </React.Fragment>
              );
            })}
          </div>
        </nav>
      )}

      {/* ANA İÇERİK */}
      <main className="flex-1 max-w-[1600px] w-full px-4 sm:px-6 lg:px-8 mx-auto py-7">{children}</main>
    </div>
  );
};
