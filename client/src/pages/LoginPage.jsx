import { useState } from "react";
import { authApi, extractApiError, saveAuthSession } from "../services/api/authApi";

export default function LoginPage({ onLoginSuccess, onNavigate }) {
  const [identifier, setIdentifier] = useState("");
  const [password, setPassword] = useState("");
  const [rememberMe, setRememberMe] = useState(false);
  const [showPassword, setShowPassword] = useState(false);
  const [error, setError] = useState("");
  const [loading, setLoading] = useState(false);

  async function handleSubmit(event) {
    event.preventDefault();
    setError("");

    if (!identifier.trim() || !password) {
      setError("Vui lòng nhập tên đăng nhập/email và mật khẩu.");
      return;
    }

    setLoading(true);
    try {
      const data = await authApi.login({
        identifier: identifier.trim(),
        username: identifier.trim(),
        password,
        rememberMe,
      });

      const user = data.user || {
        userId: data.userId,
        username: data.username,
        fullName: data.fullName,
        email: data.email,
        avatarUrl: data.avatarUrl,
      };
      saveAuthSession(data.accessToken || data.token || "", user, rememberMe);
      onLoginSuccess?.(user);
      onNavigate?.("#rooms");
    } catch (err) {
      const retryMinutes = err?.response?.data?.lockoutRemainingMinutes;
      const baseMsg = extractApiError(err, "Đăng nhập thất bại.");
      if (retryMinutes) {
        setError(`${baseMsg} (Còn khoảng ${retryMinutes} phút).`);
      } else {
        setError(baseMsg);
      }
    } finally {
      setLoading(false);
    }
  }

  return (
    <form className="auth-form" onSubmit={handleSubmit} noValidate>
      {error && <div className="alert alert-error">{error}</div>}

      <div className="form-group">
        <label htmlFor="login-identifier">Tên đăng nhập hoặc Email</label>
        <input
          id="login-identifier"
          type="text"
          value={identifier}
          onChange={(e) => setIdentifier(e.target.value)}
          placeholder="Nhập username hoặc email"
          autoComplete="username"
          required
        />
      </div>

      <div className="form-group">
        <label htmlFor="login-password">Mật khẩu</label>
        <div className="password-field">
          <input
            id="login-password"
            type={showPassword ? "text" : "password"}
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            placeholder="Nhập mật khẩu"
            autoComplete="current-password"
            required
          />
          <button
            type="button"
            className="btn-toggle"
            onClick={() => setShowPassword((v) => !v)}
          >
            {showPassword ? "Ẩn" : "Hiện"}
          </button>
        </div>
      </div>

      <div className="login-options-row">
        <label className="checkbox-row">
          <input
            type="checkbox"
            checked={rememberMe}
            onChange={(e) => setRememberMe(e.target.checked)}
          />
          <span>Ghi nhớ đăng nhập</span>
        </label>
        <a href="#forgot-password">Quên mật khẩu?</a>
      </div>

      <div className="auth-actions">
        <button type="submit" disabled={loading}>
          {loading ? "Đang đăng nhập..." : "Đăng nhập"}
        </button>
      </div>

      <p className="auth-links">
        Chưa có tài khoản? <a href="#register">Đăng ký ngay</a>
      </p>
    </form>
  );
}
