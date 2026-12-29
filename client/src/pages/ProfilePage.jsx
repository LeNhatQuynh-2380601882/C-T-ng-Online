import { useEffect, useState } from "react";
import {
  authApi,
  clearAuthSession,
  DEFAULT_AVATAR_URL,
  extractApiError,
  PASSWORD_REGEX,
  PHONE_REGEX,
  updateStoredUser,
} from "../services/api/authApi";

export default function ProfilePage({ user, onUserUpdated, onLogout, onNavigate }) {
  const [profile, setProfile] = useState({
    username: user?.username || "",
    email: user?.email || "",
    fullName: user?.fullName || "",
    phone: user?.phone || "",
    birthDate: user?.birthDate || "",
    gender: user?.gender || "",
    avatarUrl: user?.avatarUrl || "",
  });
  const [pwdForm, setPwdForm] = useState({
    currentPassword: "",
    newPassword: "",
    confirmPassword: "",
  });
  const [loadingProfile, setLoadingProfile] = useState(true);
  const [savingProfile, setSavingProfile] = useState(false);
  const [savingPassword, setSavingPassword] = useState(false);
  const [profileMsg, setProfileMsg] = useState({ type: "", text: "" });
  const [pwdMsg, setPwdMsg] = useState({ type: "", text: "" });

  useEffect(() => {
    let active = true;
    async function loadProfile() {
      setLoadingProfile(true);
      try {
        const data = await authApi.getMe();
        if (!active) return;
        setProfile({
          username: data.username || "",
          email: data.email || "",
          fullName: data.fullName || "",
          phone: data.phone || "",
          birthDate: data.birthDate || "",
          gender: data.gender || "",
          avatarUrl: data.avatarUrl || "",
        });
        updateStoredUser(data);
        onUserUpdated?.(data);
      } catch (err) {
        if (!active) return;
        if (err?.response?.status === 401) {
          clearAuthSession();
          onLogout?.();
          onNavigate?.("#login");
          return;
        }
        setProfileMsg({
          type: "error",
          text: extractApiError(err, "Không thể tải thông tin cá nhân."),
        });
      } finally {
        if (active) setLoadingProfile(false);
      }
    }
    loadProfile();
    return () => {
      active = false;
    };
  }, []);

  async function handleSaveProfile(event) {
    event.preventDefault();
    setProfileMsg({ type: "", text: "" });

    if (profile.fullName.trim().length === 0 || profile.fullName.trim().length > 100) {
      setProfileMsg({ type: "error", text: "Họ và tên không được để trống (tối đa 100 ký tự)." });
      return;
    }
    if (profile.phone.trim() && !PHONE_REGEX.test(profile.phone.trim())) {
      setProfileMsg({ type: "error", text: "Số điện thoại không hợp lệ." });
      return;
    }

    setSavingProfile(true);
    try {
      const updated = await authApi.updateMe({
        fullName: profile.fullName.trim(),
        phone: profile.phone.trim(),
        birthDate: profile.birthDate || null,
        gender: profile.gender || null,
        avatarUrl: profile.avatarUrl.trim(),
      });
      setProfile((prev) => ({
        ...prev,
        fullName: updated.fullName || "",
        phone: updated.phone || "",
        birthDate: updated.birthDate || "",
        gender: updated.gender || "",
        avatarUrl: updated.avatarUrl || "",
      }));
      updateStoredUser(updated);
      onUserUpdated?.(updated);
      setProfileMsg({ type: "success", text: "Cập nhật thông tin cá nhân thành công." });
    } catch (err) {
      setProfileMsg({
        type: "error",
        text: extractApiError(err, "Cập nhật thông tin thất bại."),
      });
    } finally {
      setSavingProfile(false);
    }
  }

  async function handleChangePassword(event) {
    event.preventDefault();
    setPwdMsg({ type: "", text: "" });

    if (!pwdForm.currentPassword) {
      setPwdMsg({ type: "error", text: "Vui lòng nhập mật khẩu hiện tại." });
      return;
    }
    if (!PASSWORD_REGEX.test(pwdForm.newPassword)) {
      setPwdMsg({
        type: "error",
        text: "Mật khẩu mới phải từ 8–64 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt.",
      });
      return;
    }
    if (pwdForm.newPassword !== pwdForm.confirmPassword) {
      setPwdMsg({ type: "error", text: "Xác nhận mật khẩu mới không khớp." });
      return;
    }

    setSavingPassword(true);
    try {
      await authApi.changePassword(pwdForm);
      clearAuthSession();
      onLogout?.();
      setPwdMsg({
        type: "success",
        text: "Đổi mật khẩu thành công. Vui lòng đăng nhập lại.",
      });
      setTimeout(() => onNavigate?.("#login"), 1200);
    } catch (err) {
      setPwdMsg({
        type: "error",
        text: extractApiError(err, "Đổi mật khẩu thất bại."),
      });
    } finally {
      setSavingPassword(false);
    }
  }

  if (loadingProfile) {
    return <p>Đang tải hồ sơ cá nhân...</p>;
  }

  return (
    <div className="auth-form">
      <form onSubmit={handleSaveProfile} noValidate>
        {profileMsg.text && (
          <div className={`alert alert-${profileMsg.type}`}>{profileMsg.text}</div>
        )}

        <div className="avatar-preview-row">
          <img
            className="avatar-preview"
            src={profile.avatarUrl.trim() || DEFAULT_AVATAR_URL}
            alt="Ảnh đại diện"
            onError={(e) => {
              e.currentTarget.src = DEFAULT_AVATAR_URL;
            }}
          />
          <div className="form-group flex-1">
            <label htmlFor="prof-avatar">Đường dẫn ảnh đại diện</label>
            <input
              id="prof-avatar"
              type="url"
              value={profile.avatarUrl}
              onChange={(e) => setProfile((p) => ({ ...p, avatarUrl: e.target.value }))}
              placeholder="/avatars/default-avatar.svg hoặc https://..."
            />
          </div>
        </div>

        <div className="form-grid-2">
          <div className="form-group">
            <label htmlFor="prof-username">Tên đăng nhập</label>
            <input id="prof-username" type="text" value={profile.username} disabled />
          </div>
          <div className="form-group">
            <label htmlFor="prof-email">Email</label>
            <input id="prof-email" type="email" value={profile.email} disabled />
          </div>
        </div>

        <div className="form-group">
          <label htmlFor="prof-fullname">Họ và tên</label>
          <input
            id="prof-fullname"
            type="text"
            value={profile.fullName}
            onChange={(e) => setProfile((p) => ({ ...p, fullName: e.target.value }))}
            required
          />
        </div>

        <div className="form-grid-2">
          <div className="form-group">
            <label htmlFor="prof-phone">Số điện thoại</label>
            <input
              id="prof-phone"
              type="tel"
              value={profile.phone}
              onChange={(e) => setProfile((p) => ({ ...p, phone: e.target.value }))}
            />
          </div>
          <div className="form-group">
            <label htmlFor="prof-birthdate">Ngày sinh</label>
            <input
              id="prof-birthdate"
              type="date"
              value={profile.birthDate}
              onChange={(e) => setProfile((p) => ({ ...p, birthDate: e.target.value }))}
            />
          </div>
        </div>

        <div className="form-group">
          <label htmlFor="prof-gender">Giới tính</label>
          <select
            id="prof-gender"
            value={profile.gender}
            onChange={(e) => setProfile((p) => ({ ...p, gender: e.target.value }))}
          >
            <option value="">-- Không chọn --</option>
            <option value="Nam">Nam</option>
            <option value="Nữ">Nữ</option>
            <option value="Khác">Khác</option>
          </select>
        </div>

        <div className="auth-actions">
          <button type="submit" disabled={savingProfile}>
            {savingProfile ? "Đang lưu..." : "Lưu thông tin"}
          </button>
        </div>
      </form>

      <hr className="section-divider" />

      <form onSubmit={handleChangePassword} noValidate>
        <h3>Đổi mật khẩu</h3>
        {pwdMsg.text && (
          <div className={`alert alert-${pwdMsg.type}`}>{pwdMsg.text}</div>
        )}
        <div className="form-group">
          <label htmlFor="pwd-current">Mật khẩu hiện tại</label>
          <input
            id="pwd-current"
            type="password"
            value={pwdForm.currentPassword}
            onChange={(e) => setPwdForm((p) => ({ ...p, currentPassword: e.target.value }))}
            autoComplete="current-password"
            required
          />
        </div>
        <div className="form-group">
          <label htmlFor="pwd-new">Mật khẩu mới</label>
          <input
            id="pwd-new"
            type="password"
            value={pwdForm.newPassword}
            onChange={(e) => setPwdForm((p) => ({ ...p, newPassword: e.target.value }))}
            autoComplete="new-password"
            required
          />
        </div>
        <div className="form-group">
          <label htmlFor="pwd-confirm">Xác nhận mật khẩu mới</label>
          <input
            id="pwd-confirm"
            type="password"
            value={pwdForm.confirmPassword}
            onChange={(e) => setPwdForm((p) => ({ ...p, confirmPassword: e.target.value }))}
            autoComplete="new-password"
            required
          />
        </div>
        <div className="auth-actions">
          <button type="submit" disabled={savingPassword}>
            {savingPassword ? "Đang đổi..." : "Đổi mật khẩu"}
          </button>
        </div>
      </form>
    </div>
  );
}
