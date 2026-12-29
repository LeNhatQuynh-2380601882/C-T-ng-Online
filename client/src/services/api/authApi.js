import axios from "axios";

const TOKEN_KEY = "cotuong_auth_token";
const USER_KEY = "cotuong_auth_user";

export const DEFAULT_AVATAR_URL = "/avatars/default-avatar.svg";
export const GAME_HEARTBEAT_INTERVAL_MS = 5 * 60 * 1000; // 5 phút/lần khi ở màn hình chơi cờ

export const apiClient = axios.create({
  baseURL: import.meta.env.VITE_API_BASE_URL || "",
  headers: {
    "Content-Type": "application/json",
  },
});

export function getStoredToken() {
  return localStorage.getItem(TOKEN_KEY) || sessionStorage.getItem(TOKEN_KEY) || "";
}

export function getStoredUser() {
  const raw = localStorage.getItem(USER_KEY) || sessionStorage.getItem(USER_KEY);
  if (!raw) return null;
  try {
    return JSON.parse(raw);
  } catch {
    return null;
  }
}

export function saveAuthSession(token, user, rememberMe = false) {
  clearAuthSession();
  const storage = rememberMe ? localStorage : sessionStorage;
  if (token) storage.setItem(TOKEN_KEY, token);
  if (user) storage.setItem(USER_KEY, JSON.stringify(user));
}

export function updateStoredUser(user) {
  if (!user) return;
  if (localStorage.getItem(TOKEN_KEY)) {
    localStorage.setItem(USER_KEY, JSON.stringify(user));
  } else if (sessionStorage.getItem(TOKEN_KEY)) {
    sessionStorage.setItem(USER_KEY, JSON.stringify(user));
  }
}

export function clearAuthSession() {
  localStorage.removeItem(TOKEN_KEY);
  localStorage.removeItem(USER_KEY);
  sessionStorage.removeItem(TOKEN_KEY);
  sessionStorage.removeItem(USER_KEY);
}

apiClient.interceptors.request.use((config) => {
  const token = getStoredToken();
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }
  return config;
});

export function extractApiError(err, fallback = "Đã xảy ra lỗi, vui lòng thử lại.") {
  const data = err?.response?.data;
  if (!data) return err?.message || fallback;
  if (Array.isArray(data.errors) && data.errors.length > 0) {
    return data.errors.join(" ");
  }
  if (typeof data.error === "string" && data.error.trim()) {
    return data.error;
  }
  if (typeof data.message === "string" && data.message.trim()) {
    return data.message;
  }
  return fallback;
}

export const USERNAME_REGEX = /^[A-Za-z0-9_]{6,30}$/;
export const PASSWORD_REGEX = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^A-Za-z0-9\s])\S{8,64}$/;
export const EMAIL_REGEX = /^[^@\s]+@[^@\s]+\.[^@\s]+$/;
export const PHONE_REGEX = /^[0-9+\-\s()]{8,20}$/;

export const authApi = {
  register: (payload) => apiClient.post("/api/auth/register", payload).then((r) => r.data),
  verifyOtp: (payload) => apiClient.post("/api/auth/verify-otp", payload).then((r) => r.data),
  resendOtp: (payload) => apiClient.post("/api/auth/resend-otp", payload).then((r) => r.data),
  login: (payload) => apiClient.post("/api/auth/login", payload).then((r) => r.data),
  logout: () => apiClient.post("/api/auth/logout").then((r) => r.data),
  ping: () => apiClient.post("/api/auth/ping").then((r) => r.data),
  forgotPassword: (payload) => apiClient.post("/api/auth/forgot-password", payload).then((r) => r.data),
  verifyResetOtp: (payload) => apiClient.post("/api/auth/verify-reset-otp", payload).then((r) => r.data),
  resetPassword: (payload) => apiClient.post("/api/auth/reset-password", payload).then((r) => r.data),
  changePassword: (payload) => apiClient.put("/api/auth/change-password", payload).then((r) => r.data),
  getMe: () => apiClient.get("/api/users/me").then((r) => r.data),
  updateMe: (payload) => apiClient.put("/api/users/me", payload).then((r) => r.data),
};
