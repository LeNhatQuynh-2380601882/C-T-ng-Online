import { useEffect, useState } from "react";
import {
  authApi,
  EMAIL_REGEX,
  extractApiError,
  PASSWORD_REGEX,
} from "../services/api/authApi";

export default function ForgotPasswordPage({ onNavigate }) {
  const [step, setStep] = useState("email"); // "email" | "otp" | "reset"
  const [email, setEmail] = useState("");
  const [otp, setOtp] = useState("");
  const [resetToken, setResetToken] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [showNew, setShowNew] = useState(false);
  const [showConfirm, setShowConfirm] = useState(false);
  const [cooldown, setCooldown] = useState(0);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    if (cooldown <= 0) return;
    const timer = setInterval(() => {
      setCooldown((prev) => (prev > 1 ? prev - 1 : 0));
    }, 1000);
    return () => clearInterval(timer);
  }, [cooldown]);

  async function handleRequestOtp(event) {
    event.preventDefault();
    setError("");
    setNotice("");

    const trimmedEmail = email.trim();
    if (!EMAIL_REGEX.test(trimmedEmail)) {
      setError("Vui lòng nhập email đúng định dạng.");
      return;
    }

    setLoading(true);
    try {
      const res = await authApi.forgotPassword({ email: trimmedEmail });
      setStep("otp");
      setCooldown(60);
      setNotice(
        res?.message ||
          "Nếu email hợp lệ và đã kích hoạt, hệ thống đã gửi mã OTP đặt lại mật khẩu.",
      );
    } catch (err) {
      const retry = err?.response?.data?.retryAfterSeconds;
      if (retry > 0) setCooldown(retry);
      setError(extractApiError(err, "Không thể gửi yêu cầu đặt lại mật khẩu."));
    } finally {
      setLoading(false);
    }
  }

  async function handleResendOtp() {
    if (cooldown > 0 || loading) return;
    setError("");
    setNotice("");
    setLoading(true);
    try {
      const res = await authApi.forgotPassword({ email: email.trim() });
      setCooldown(60);
      setNotice(
        res?.message ||
          "Nếu email hợp lệ và đã kích hoạt, mã OTP mới đã được gửi (mã cũ đã bị hủy).",
      );
    } catch (err) {
      const retry = err?.response?.data?.retryAfterSeconds;
      if (retry > 0) setCooldown(retry);
      setError(extractApiError(err, "Không thể gửi lại mã OTP."));
    } finally {
      setLoading(false);
    }
  }

  async function handleVerifyOtp(event) {
    event.preventDefault();
    setError("");
    setNotice("");

    const trimmedOtp = otp.trim();
    if (!/^\d{6}$/.test(trimmedOtp)) {
      setError("Mã OTP phải gồm đúng 6 chữ số.");
      return;
    }

    setLoading(true);
    try {
      const res = await authApi.verifyResetOtp({
        email: email.trim(),
        otp: trimmedOtp,
      });
      setResetToken(res?.resetToken || "");
      setStep("reset");
      setNotice(
        res?.message ||
          "Xác thực OTP thành công. Bạn có 10 phút để hoàn tất đặt mật khẩu mới.",
      );
    } catch (err) {
      setError(extractApiError(err, "Mã OTP không đúng hoặc đã hết hạn."));
    } finally {
      setLoading(false);
    }
  }

  async function handleResetPassword(event) {
    event.preventDefault();
    setError("");
    setNotice("");

    if (!PASSWORD_REGEX.test(newPassword)) {
      setError(
        "Mật khẩu mới phải từ 8–64 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt (không chứa khoảng trắng).",
      );
      return;
    }
    if (newPassword !== confirmPassword) {
      setError("Xác nhận mật khẩu mới không khớp.");
      return;
    }

    setLoading(true);
    try {
      const res = await authApi.resetPassword({
        email: email.trim(),
        resetToken,
        otp: otp.trim(),
        newPassword,
        confirmPassword,
      });
      setNotice(res?.message || "Đặt lại mật khẩu thành công! Đang chuyển về trang đăng nhập...");
      setTimeout(() => {
        onNavigate?.("#login");
      }, 1200);
    } catch (err) {
      setError(extractApiError(err, "Không thể đặt lại mật khẩu."));
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="auth-form">
      {notice && <div className="alert alert-success">{notice}</div>}
      {error && <div className="alert alert-error">{error}</div>}

      {step === "email" && (
        <form onSubmit={handleRequestOtp} noValidate>
          <p className="auth-subtitle">
            Nhập email đã đăng ký để nhận mã OTP đặt lại mật khẩu.
          </p>
          <div className="form-group">
            <label htmlFor="fp-email">Email</label>
            <input
              id="fp-email"
              type="email"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              placeholder="email@example.com"
              autoComplete="email"
              required
            />
          </div>
          <div className="auth-actions">
            <button type="submit" disabled={loading}>
              {loading ? "Đang gửi..." : "Gửi mã OTP"}
            </button>
          </div>
        </form>
      )}

      {step === "otp" && (
        <form onSubmit={handleVerifyOtp} noValidate>
          <p className="auth-subtitle">
            Nhập mã OTP 6 chữ số đã gửi tới <strong>{email.trim()}</strong> (hiệu lực 5 phút).
          </p>
          <div className="form-group">
            <label htmlFor="fp-otp">Mã OTP</label>
            <input
              id="fp-otp"
              type="text"
              inputMode="numeric"
              maxLength={6}
              value={otp}
              onChange={(e) => setOtp(e.target.value.replace(/\D/g, ""))}
              placeholder="Nhập 6 chữ số OTP"
              required
            />
          </div>
          <div className="auth-actions">
            <button type="submit" disabled={loading}>
              {loading ? "Đang xác thực..." : "Xác nhận OTP"}
            </button>
            <button
              type="button"
              className="btn-secondary"
              disabled={cooldown > 0 || loading}
              onClick={handleResendOtp}
            >
              {cooldown > 0 ? `Gửi lại (${cooldown}s)` : "Gửi lại OTP"}
            </button>
          </div>
        </form>
      )}

      {step === "reset" && (
        <form onSubmit={handleResetPassword} noValidate>
          <div className="form-group">
            <label htmlFor="fp-new-password">Mật khẩu mới</label>
            <div className="password-field">
              <input
                id="fp-new-password"
                type={showNew ? "text" : "password"}
                value={newPassword}
                onChange={(e) => setNewPassword(e.target.value)}
                placeholder="8–64 ký tự: hoa, thường, số, ký tự đặc biệt"
                autoComplete="new-password"
                required
              />
              <button
                type="button"
                className="btn-toggle"
                onClick={() => setShowNew((v) => !v)}
              >
                {showNew ? "Ẩn" : "Hiện"}
              </button>
            </div>
          </div>

          <div className="form-group">
            <label htmlFor="fp-confirm-password">Xác nhận mật khẩu mới</label>
            <div className="password-field">
              <input
                id="fp-confirm-password"
                type={showConfirm ? "text" : "password"}
                value={confirmPassword}
                onChange={(e) => setConfirmPassword(e.target.value)}
                placeholder="Nhập lại mật khẩu mới"
                autoComplete="new-password"
                required
              />
              <button
                type="button"
                className="btn-toggle"
                onClick={() => setShowConfirm((v) => !v)}
              >
                {showConfirm ? "Ẩn" : "Hiện"}
              </button>
            </div>
          </div>

          <div className="auth-actions">
            <button type="submit" disabled={loading}>
              {loading ? "Đang cập nhật..." : "Đặt mật khẩu mới"}
            </button>
          </div>
        </form>
      )}

      <p className="auth-links">
        <a href="#login">Quay lại trang đăng nhập</a>
      </p>
    </div>
  );
}
