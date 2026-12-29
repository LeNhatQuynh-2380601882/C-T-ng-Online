import { useEffect, useState } from "react";
import {
  authApi,
  DEFAULT_AVATAR_URL,
  EMAIL_REGEX,
  extractApiError,
  PASSWORD_REGEX,
  PHONE_REGEX,
  USERNAME_REGEX,
} from "../services/api/authApi";

export default function RegisterPage({ onNavigate }) {
  const [step, setStep] = useState("form"); // "form" | "otp"
  const [form, setForm] = useState({
    username: "",
    password: "",
    confirmPassword: "",
    fullName: "",
    email: "",
    phone: "",
    birthDate: "",
    gender: "",
    avatarUrl: "",
    acceptTerms: false,
  });
  const [showPassword, setShowPassword] = useState(false);
  const [showConfirm, setShowConfirm] = useState(false);
  const [otp, setOtp] = useState("");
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

  function updateField(field, value) {
    setForm((prev) => ({ ...prev, [field]: value }));
  }

  function validateForm() {
    const username = form.username.trim();
    const fullName = form.fullName.trim();
    const email = form.email.trim();

    if (!USERNAME_REGEX.test(username)) {
      return "Tên đăng nhập phải từ 6–30 ký tự, chỉ gồm chữ, số và dấu gạch dưới (_).";
    }
    if (!PASSWORD_REGEX.test(form.password)) {
      return "Mật khẩu phải từ 8–64 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt (không chứa khoảng trắng).";
    }
    if (form.password !== form.confirmPassword) {
      return "Xác nhận mật khẩu không khớp.";
    }
    if (!fullName || fullName.length > 100) {
      return "Họ và tên là bắt buộc (tối đa 100 ký tự).";
    }
    if (!EMAIL_REGEX.test(email)) {
      return "Email bắt buộc và phải đúng định dạng.";
    }
    if (form.phone.trim() && !PHONE_REGEX.test(form.phone.trim())) {
      return "Số điện thoại không hợp lệ.";
    }
    if (!form.acceptTerms) {
      return "Bạn phải đồng ý với điều khoản sử dụng để đăng ký.";
    }
    return "";
  }

  async function handleRegister(event) {
    event.preventDefault();
    setError("");
    setNotice("");

    const validationError = validateForm();
    if (validationError) {
      setError(validationError);
      return;
    }

    setLoading(true);
    try {
      await authApi.register({
        username: form.username.trim(),
        password: form.password,
        confirmPassword: form.confirmPassword,
        fullName: form.fullName.trim(),
        email: form.email.trim(),
        phone: form.phone.trim() || null,
        birthDate: form.birthDate || null,
        gender: form.gender || null,
        avatarUrl: form.avatarUrl.trim() || null,
        acceptTerms: form.acceptTerms,
      });
      setStep("otp");
      setCooldown(60);
      setNotice(
        "Mã OTP 6 chữ số đã được gửi tới email của bạn. Mã có hiệu lực 5 phút (tối đa 5 lần nhập sai). Tài khoản chưa kích hoạt sau 24 giờ sẽ tự động bị xóa.",
      );
    } catch (err) {
      setError(extractApiError(err, "Đăng ký thất bại."));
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
      await authApi.verifyOtp({
        username: form.username.trim(),
        otp: trimmedOtp,
      });
      setNotice("Kích hoạt tài khoản thành công! Đang chuyển sang trang đăng nhập...");
      setTimeout(() => {
        onNavigate?.("#login");
      }, 1200);
    } catch (err) {
      setError(extractApiError(err, "Xác thực OTP thất bại."));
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
      const res = await authApi.resendOtp({
        username: form.username.trim(),
        email: form.email.trim(),
      });
      setCooldown(res?.retryAfterSeconds || 60);
      setNotice(res?.message || "Đã gửi lại mã OTP mới tới email của bạn.");
    } catch (err) {
      const retry = err?.response?.data?.retryAfterSeconds;
      if (retry > 0) setCooldown(retry);
      setError(extractApiError(err, "Không thể gửi lại OTP."));
    } finally {
      setLoading(false);
    }
  }

  if (step === "otp") {
    return (
      <form className="auth-form" onSubmit={handleVerifyOtp}>
        <p className="auth-subtitle">
          Xác thực OTP cho tài khoản <strong>{form.username.trim()}</strong> ({form.email.trim()})
        </p>

        {notice && <div className="alert alert-success">{notice}</div>}
        {error && <div className="alert alert-error">{error}</div>}

        <div className="form-group">
          <label htmlFor="register-otp">Mã OTP (6 chữ số)</label>
          <input
            id="register-otp"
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
            {loading ? "Đang xác thực..." : "Xác thực & Kích hoạt"}
          </button>
          <button
            type="button"
            className="btn-secondary"
            disabled={cooldown > 0 || loading}
            onClick={handleResendOtp}
          >
            {cooldown > 0 ? `Gửi lại OTP (${cooldown}s)` : "Gửi lại OTP"}
          </button>
        </div>

        <p className="auth-links">
          <a href="#login">Quay lại trang đăng nhập</a>
        </p>
      </form>
    );
  }

  return (
    <form className="auth-form" onSubmit={handleRegister} noValidate>
      {notice && <div className="alert alert-success">{notice}</div>}
      {error && <div className="alert alert-error">{error}</div>}

      <div className="avatar-preview-row">
        <img
          className="avatar-preview"
          src={form.avatarUrl.trim() || DEFAULT_AVATAR_URL}
          alt="Ảnh đại diện xem trước"
          onError={(e) => {
            e.currentTarget.src = DEFAULT_AVATAR_URL;
          }}
        />
        <div className="form-group flex-1">
          <label htmlFor="reg-avatar">Ảnh đại diện (URL, tùy chọn)</label>
          <input
            id="reg-avatar"
            type="url"
            value={form.avatarUrl}
            onChange={(e) => updateField("avatarUrl", e.target.value)}
            placeholder="Để trống để dùng ảnh mặc định"
          />
        </div>
      </div>

      <div className="form-group">
        <label htmlFor="reg-username">Tên đăng nhập *</label>
        <input
          id="reg-username"
          type="text"
          value={form.username}
          onChange={(e) => updateField("username", e.target.value)}
          placeholder="6–30 ký tự (chữ, số, _)"
          autoComplete="username"
          required
        />
      </div>

      <div className="form-group">
        <label htmlFor="reg-fullname">Họ và tên *</label>
        <input
          id="reg-fullname"
          type="text"
          value={form.fullName}
          onChange={(e) => updateField("fullName", e.target.value)}
          placeholder="Nguyễn Văn A"
          autoComplete="name"
          required
        />
      </div>

      <div className="form-group">
        <label htmlFor="reg-email">Email *</label>
        <input
          id="reg-email"
          type="email"
          value={form.email}
          onChange={(e) => updateField("email", e.target.value)}
          placeholder="email@example.com"
          autoComplete="email"
          required
        />
      </div>

      <div className="form-group">
        <label htmlFor="reg-password">Mật khẩu *</label>
        <div className="password-field">
          <input
            id="reg-password"
            type={showPassword ? "text" : "password"}
            value={form.password}
            onChange={(e) => updateField("password", e.target.value)}
            placeholder="8–64 ký tự: hoa, thường, số, ký tự đặc biệt"
            autoComplete="new-password"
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

      <div className="form-group">
        <label htmlFor="reg-confirm">Xác nhận mật khẩu *</label>
        <div className="password-field">
          <input
            id="reg-confirm"
            type={showConfirm ? "text" : "password"}
            value={form.confirmPassword}
            onChange={(e) => updateField("confirmPassword", e.target.value)}
            placeholder="Nhập lại mật khẩu"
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

      <div className="form-grid-2">
        <div className="form-group">
          <label htmlFor="reg-phone">Số điện thoại (tùy chọn)</label>
          <input
            id="reg-phone"
            type="tel"
            value={form.phone}
            onChange={(e) => updateField("phone", e.target.value)}
            placeholder="0901234567"
            autoComplete="tel"
          />
        </div>

        <div className="form-group">
          <label htmlFor="reg-birthdate">Ngày sinh (tùy chọn)</label>
          <input
            id="reg-birthdate"
            type="date"
            value={form.birthDate}
            onChange={(e) => updateField("birthDate", e.target.value)}
          />
        </div>
      </div>

      <div className="form-group">
        <label htmlFor="reg-gender">Giới tính (tùy chọn)</label>
        <select
          id="reg-gender"
          value={form.gender}
          onChange={(e) => updateField("gender", e.target.value)}
        >
          <option value="">-- Không chọn --</option>
          <option value="Nam">Nam</option>
          <option value="Nữ">Nữ</option>
          <option value="Khác">Khác</option>
        </select>
      </div>

      <label className="checkbox-row">
        <input
          type="checkbox"
          checked={form.acceptTerms}
          onChange={(e) => updateField("acceptTerms", e.target.checked)}
        />
        <span>Tôi đồng ý với Điều khoản sử dụng của Cờ Tướng Online *</span>
      </label>

      <div className="auth-actions">
        <button type="submit" disabled={loading}>
          {loading ? "Đang gửi OTP..." : "Đăng ký tài khoản"}
        </button>
      </div>

      <p className="auth-links">
        Đã có tài khoản? <a href="#login">Đăng nhập ngay</a>
      </p>
    </form>
  );
}
