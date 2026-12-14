import React, { createContext, useContext, useState, useEffect, useCallback } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  TOKEN_STORAGE_KEY,
  USER_STORAGE_KEY,
  authApi,
  meApi,
  setSessionInvalidHandler,
} from '../api/client';
import { hasManagementAccess as computeManagementAccess } from '../lib/access';
import { tourSessionKey } from '../lib/tour';
import type { LoginResponse, MeProfileDto, UserInfoDto } from '../types';

export const PROFILE_QUERY_KEY = 'me-profile';

/** Message shown on the login page after the backend invalidated the session. */
export const SESSION_MESSAGE_STORAGE_KEY = 'selcuk_sds_session_message';

/** Which hat a management user is wearing: their own courses, or the Dekanlık / Bölüm Başkanı panels. */
export type ViewMode = 'instructor' | 'management';
export const VIEW_MODE_STORAGE_KEY = 'selcuk_sds_view_mode';

function readStoredViewMode(): ViewMode | null {
  const raw = sessionStorage.getItem(VIEW_MODE_STORAGE_KEY);
  return raw === 'instructor' || raw === 'management' ? raw : null;
}

/**
 * In the instructor view the profile is stripped of institutional roles, so every menu, route and
 * capability check shows only what a plain instructor account would see. UI only: the backend
 * still authorizes each request with the real roles.
 */
export function profileForView(profile: MeProfileDto | null, mode: ViewMode): MeProfileDto | null {
  if (!profile || mode === 'management') return profile;
  return { ...profile, isFacultyManagement: false, headOfDepartments: [] };
}

interface AuthContextValue {
  user: UserInfoDto | null;
  token: string | null;
  isAuthenticated: boolean;
  /** Roles and offering assignments from `/api/me/profile`, as seen in the current view mode. */
  profile: MeProfileDto | null;
  /** The account's real profile, independent of the view mode (e.g. for the first-login tour). */
  realProfile: MeProfileDto | null;
  /** Active view: management users switch between their own courses and their panels. */
  viewMode: ViewMode;
  setViewMode: (mode: ViewMode) => void;
  /** The real account holds Dekanlık or Bölüm Başkanı rights (independent of the view mode). */
  canSwitchToManagement: boolean;
  /** Real Dekanlık membership, for labels on the view switch. */
  isFacultyManagementAccount: boolean;
  profileLoading: boolean;
  isFacultyManagement: boolean;
  /** Dekanlık or Bölüm Başkanı. */
  hasManagementAccess: boolean;
  isLoading: boolean;
  setSession: (response: LoginResponse) => void;
  logout: () => void;
  refreshUser: () => Promise<void>;
  refreshProfile: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | undefined>(undefined);

export const AuthProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const queryClient = useQueryClient();
  const [token, setToken] = useState<string | null>(() => localStorage.getItem(TOKEN_STORAGE_KEY));
  const [user, setUser] = useState<UserInfoDto | null>(() => {
    const raw = localStorage.getItem(USER_STORAGE_KEY);
    if (!raw) return null;
    try {
      return JSON.parse(raw) as UserInfoDto;
    } catch {
      return null;
    }
  });
  const [isLoading, setIsLoading] = useState<boolean>(!!token && !user);
  const [storedViewMode, setStoredViewMode] = useState<ViewMode | null>(readStoredViewMode);

  const setViewMode = useCallback((mode: ViewMode) => {
    sessionStorage.setItem(VIEW_MODE_STORAGE_KEY, mode);
    setStoredViewMode(mode);
  }, []);

  const resetViewMode = useCallback(() => {
    sessionStorage.removeItem(VIEW_MODE_STORAGE_KEY);
    setStoredViewMode(null);
  }, []);

  const setSession = useCallback((response: LoginResponse) => {
    const nextUser: UserInfoDto = {
      ...response.user,
      mustChangePassword: response.mustChangePassword,
    };
    queryClient.clear();
    localStorage.setItem(TOKEN_STORAGE_KEY, response.token);
    localStorage.setItem(USER_STORAGE_KEY, JSON.stringify(nextUser));
    sessionStorage.removeItem(SESSION_MESSAGE_STORAGE_KEY);
    // A new sign-in is a new session: a tour closed without "Bir daha gösterme" shows again.
    sessionStorage.removeItem(tourSessionKey(response.user.id));
    resetViewMode();
    setToken(response.token);
    setUser(nextUser);
  }, [queryClient, resetViewMode]);

  const logout = useCallback(() => {
    queryClient.clear();
    localStorage.removeItem(TOKEN_STORAGE_KEY);
    localStorage.removeItem(USER_STORAGE_KEY);
    resetViewMode();
    setToken(null);
    setUser(null);
  }, [queryClient, resetViewMode]);

  useEffect(() => {
    setSessionInvalidHandler((message) => {
      if (message) {
        sessionStorage.setItem(SESSION_MESSAGE_STORAGE_KEY, message);
      }
      logout();
    });
    return () => setSessionInvalidHandler(null);
  }, [logout]);

  const refreshUser = useCallback(async () => {
    const storedToken = localStorage.getItem(TOKEN_STORAGE_KEY);
    if (!storedToken) {
      setUser(null);
      return;
    }
    try {
      const me = await authApi.me();
      localStorage.setItem(USER_STORAGE_KEY, JSON.stringify(me));
      setUser(me);
    } catch {
      logout();
    }
  }, [logout]);

  useEffect(() => {
    if (token) {
      setIsLoading(true);
      refreshUser().finally(() => setIsLoading(false));
    }
  }, [token, refreshUser]);

  const profileEnabled = !!token && !!user && !user.mustChangePassword;
  const { data: profile, isLoading: profileQueryLoading } = useQuery({
    queryKey: [PROFILE_QUERY_KEY, user?.id],
    queryFn: () => meApi.profile(),
    enabled: profileEnabled,
    staleTime: 60_000,
  });

  const refreshProfile = useCallback(async () => {
    await queryClient.invalidateQueries({ queryKey: [PROFILE_QUERY_KEY] });
  }, [queryClient]);

  const realProfile = profileEnabled ? profile ?? null : null;
  const canSwitchToManagement = computeManagementAccess(realProfile);
  const viewMode: ViewMode = canSwitchToManagement ? storedViewMode ?? 'management' : 'instructor';
  const currentProfile = profileForView(realProfile, viewMode);

  return (
    <AuthContext.Provider
      value={{
        user,
        token,
        isAuthenticated: !!token && !!user,
        profile: currentProfile,
        realProfile,
        viewMode,
        setViewMode,
        canSwitchToManagement,
        isFacultyManagementAccount: !!realProfile?.isFacultyManagement,
        profileLoading: profileEnabled && profileQueryLoading,
        isFacultyManagement: !!currentProfile?.isFacultyManagement,
        hasManagementAccess: computeManagementAccess(currentProfile),
        isLoading,
        setSession,
        logout,
        refreshUser,
        refreshProfile,
      }}
    >
      {children}
    </AuthContext.Provider>
  );
};

export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext);
  if (!ctx) {
    throw new Error('useAuth must be used within an AuthProvider');
  }
  return ctx;
}
