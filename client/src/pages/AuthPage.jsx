import { useEffect, useState } from "react";
import axios from "axios";

const titles = {
  login: "Đăng nhập",
  register: "Tạo tài khoản",
  verify: "Xác thực tài khoản",
  forgot: "Quên mật khẩu",
  reset: "Đặt lại mật khẩu",
};
const policy = "8–64 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt.";
const preview = import.meta.env.DEV && new URLSearchParams(location.search).has("preview");

function Password({ confirm, login }) {
  const [visible, show] = useState(false);
  return <label>
    {confirm ? "Xác nhận mật khẩu" : login ? "Mật khẩu" : "Mật khẩu mới"}
    <span className="secret">
      <input name={confirm ? "confirmPassword" : "password"} required
        autoComplete={login ? "current-password" : "new-password"}
        placeholder={confirm ? "Nhập lại mật khẩu" : "Nhập mật khẩu"}
        type={visible ? "text" : "password"} />
      <button type="button" className="link" onClick={() => show(!visible)}
        aria-label={visible ? "Ẩn mật khẩu" : "Hiện mật khẩu"}>
        <svg width="21" height="21" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.7">
          <path d="M2 12Q12 -3 22 12Q12 27 2 12Z"/><circle cx="12" cy="12" r="3"/>
          {visible && <path d="M3 3L21 21"/>}
        </svg>
      </button>
    </span>
    {!login && !confirm && <small>{policy}</small>}
  </label>;
}

function Artwork() {
  return <aside className="art">
    <div className="brand"><b>帥</b> Cờ Tướng Online</div>
    <svg viewBox="0 0 400 460" aria-hidden="true">
      <circle cx="205" cy="197" r="145" fill="#f3b966"/>
      <path fill="#dc8649" d="M0 211l80-48 30 16 48-47 52 50 32-16 33 15 69-58 56 72v220H0Z"/>
      <path fill="#a84229" d="M0 240l79-36 53 24 104-30 47 13 117-47v255H0Z"/>
      <path stroke="#ffdfa0" strokeWidth="2" fill="none" d="M17 119h108m-81-9h52m183 37h115m-92-10h59M131 82h64"/>
      <path fill="#72201c" d="M0 206l50 10 66 43 115-13 103-29 66 7v236H0Z"/>
      <g transform="translate(200 312) scale(1 .63) rotate(-30)" stroke="#efb76c" fill="none" opacity=".65">
        {Array.from({length:9}, (_,i) => <path key={i} d={'M-350 '+(i*70-280)+'h700 M'+(i*70-280)+' -350v700'}/>)}
        <path d="M-140 -140L0 0M-140 0L0 -140"/>
      </g>
      {[[299,235,"炮"],[95,282,"馬"],[213,340,"帥"]].map(([x,y,c],i) =>
        <g key={c} transform={'translate('+x+' '+y+') scale('+(i===2?1.23:.9)+')'}>
          <ellipse cy="22" rx="62" ry="46" fill="#480f0c" opacity=".5"/>
          <ellipse cy="13" rx="61" ry="46" fill="#c47b38"/>
          <g transform="scale(1 .76)" stroke={i===1?"#342624":"#ab3020"}>
            <circle r="61" fill="#ffe0a0"/><circle r="53" strokeWidth="3" fill="none"/>
            <text textAnchor="middle" y="24" fontFamily="serif" fontSize="69" fill={i===1?"#342624":"#ab3020"}>{c}</text>
          </g>
        </g>)}
    </svg>
  </aside>;
}

export default function AuthPage({ onLogin }) {
  const [page, setPage] = useState("login");
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [busy, setBusy] = useState(false);
  const [target, setTarget] = useState({});
  const [sent, setSent] = useState(0);
  const [now, setNow] = useState(Date.now);
  const [wrong, setWrong] = useState(0);
  const [inactive, setInactive] = useState(false);
  const login = page === "login", register = page === "register", forgot = page === "forgot";
  const otp = page === "verify" || page === "reset";
  const elapsed = Math.floor((now - sent) / 1000);
  const remaining = Math.max(0, 300 - elapsed);

  useEffect(() => {
    if (!otp) return;
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, [otp]);

  function go(next, message = "") {
    setPage(next);
    setNotice(message);
    setError("");
    setInactive(false);
  }

  function startCode(next, account, data) {
    const time = Date.now();
    if (next === "verify") sessionStorage.setItem("otp:" + account.username, String(time));
    setSent(time);
    setNow(time);
    setWrong(0);
    setTarget(account);
    go(next, import.meta.env.DEV && data.otpPreview ? "Mã thử nghiệm: " + data.otpPreview : "");
  }

  async function request(endpoint, body, done) {
    setBusy(true);
    setError("");
    setInactive(false);
    try {
      if (preview) {
        if (endpoint === "login" && body.username === "inactive") {
          setTarget({ username: body.username });
          setInactive(true);
          setError("Tài khoản chưa kích hoạt.");
        } else if (endpoint === "verify-otp" && body.otp !== "123456") {
          setWrong(wrong + 1);
          setError("Mã không đúng. Bạn còn " + (4 - wrong) + " lần thử.");
        } else {
          const username = body.username || "demo";
          const userId = Array.from(username).reduce((id, c) => (id * 31 + c.charCodeAt(0)) % 999983, 1) + 100;
          done({ otpPreview: "123456", username, userId });
        }
        return;
      }
      const { data } = await axios.post("/api/auth/" + endpoint, body, { timeout: 15000 });
      done(data);
    } catch (e) {
      const status = e.response?.status;
      const message = e.response?.data?.error || "";
      if (status === 403 && login) {
        setTarget({ username: body.username });
        setInactive(true);
        setError("Tài khoản chưa kích hoạt. Hãy nhập mã xác thực để tiếp tục.");
      } else if (status === 401) setError("Tên đăng nhập, email hoặc mật khẩu không đúng.");
      else if (status === 409) setError("Tên đăng nhập hoặc email đã được sử dụng.");
      else if (status === 404 || status === 405) setError("Máy chủ chưa hỗ trợ chức năng này.");
      else if (!status || status >= 500) setError("Không thể kết nối dịch vụ tài khoản. Vui lòng thử lại sau.");
      else if (otp && /OTP sai|Nhap sai/.test(message)) {
        const count = 5 - Number(message.match(/con (\d)/)?.[1] ?? 0);
        setWrong(count);
        setError(count < 5 ? "Mã không đúng. Bạn còn " + (5-count) + " lần thử." : "Đã nhập sai 5 lần.");
      } else if (/het han/.test(message)) setError("Mã không tồn tại hoặc đã hết hạn.");
      else setError(message || "Vui lòng kiểm tra lại thông tin đã nhập.");
    } finally {
      setBusy(false);
    }
  }

  function sendCode(account, reset) {

    request(reset ? "forgot-password" : "resend-otp", account,
      data => startCode(reset ? "reset" : "verify", account, data));
  }

  function submit(event) {
    event.preventDefault();
    const data = Object.fromEntries(new FormData(event.currentTarget));
    if (login) {
      data.username = data.username.trim();
      if (!data.username) return setError("Vui lòng nhập tên đăng nhập hoặc email.");
      return request("login", data, onLogin);
    }
    if (register || forgot) {
      data.email = data.email.trim();
      if (!/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(data.email)) return setError("Email không hợp lệ.");
      if (forgot) return sendCode(data, true);
      if (!/^[A-Za-z0-9_]{6,30}$/.test(data.username)) return setError("Tên đăng nhập cần 6–30 ký tự, chỉ gồm chữ cái không dấu, số và dấu gạch dưới.");
      data.fullName = data.fullName.trim();
      if (!data.fullName) return setError("Vui lòng nhập họ tên.");
      data.acceptTerms = !!data.acceptTerms;
      if (!data.acceptTerms) return setError("Bạn cần đồng ý với điều khoản sử dụng.");
    }
    if (otp && !/^\d{6}$/.test(data.otp)) return setError("Mã xác thực phải gồm 6 chữ số.");
    if (register || page === "reset") {
      if (!/^(?=.*[a-z])(?=.*[A-Z])(?=.*[0-9])(?=.*[^a-zA-Z0-9\s]).{8,64}$/.test(data.password))
        return setError("Mật khẩu cần " + policy);
      if (data.password !== data.confirmPassword) return setError("Mật khẩu xác nhận không khớp.");
    }
    if (register) return request("register", data, result => startCode("verify", { username: data.username }, result));
    if (preview && page === "reset") {
      if (data.otp !== "123456") {
        setWrong(wrong + 1);
        return setError("Mã không đúng.");
      }
      return go("login", "Đã hoàn tất bản xem thử. Mật khẩu thật không thay đổi.");
    }
    request(page === "verify" ? "verify-otp" : "reset-password", { ...target, ...data },
      () => go("login", page === "verify" ? "Đăng ký thành công. Mời bạn đăng nhập." : "Đã đổi mật khẩu. Mời bạn đăng nhập."));
  }

  return <main className="auth">
    <Artwork />
    <form key={page} onSubmit={submit}>
      <fieldset disabled={busy}>
        <h1>{titles[page]}</h1>
        <p>{login ? "Chào mừng bạn trở lại kỳ đài!" : register ? "Đăng ký để bắt đầu ván cờ đầu tiên." :
          forgot ? "Nhập email đã đăng ký để nhận mã xác thực." :
          "Nhập mã gồm 6 chữ số cho " + (target.email || target.username) + "."}</p>
        {preview && <p>Bản xem thử • Dùng dữ liệu giả. Không gửi thông tin đến máy chủ.</p>}
        {notice && <p role="status">{notice}</p>}
        {(login || register) && <label>{login ? "Tên đăng nhập hoặc email" : "Tên đăng nhập"}
          <input name="username" required autoComplete="username" placeholder={login ? "Nhập tên đăng nhập hoặc email" : "6–30 ký tự, chỉ gồm A–Z, a–z, 0–9, _"}/>
        </label>}
        {register && <label>Họ tên<input required name="fullName" maxLength="100" autoComplete="name" placeholder="Nguyễn Văn An"/></label>}
        {(register || forgot) && <label>Email<input name="email" type="email" required maxLength="100" autoComplete="email" placeholder="ban@example.com"/></label>}
        {otp && <>
          <label>Mã xác thực<input name="otp" className="otp" required inputMode="numeric" autoComplete="one-time-code" placeholder="000000" maxLength="6"/></label>
          <div className="row">
            {wrong >= 5 ? "Mã đã bị khóa" : !remaining ? "Mã đã hết hạn" : "Còn " + Math.floor(remaining/60) + ":" + String(remaining%60).padStart(2,"0")}
            <button className="link" type="button" disabled={elapsed < 60} onClick={() => sendCode(target, page === "reset")}>Gửi lại mã {elapsed < 60 && "("+ (60-elapsed) +"s)"}</button>
          </div>
        </>}
        {!forgot && page !== "verify" && <Password login={login}/>}
        {(register || page === "reset") && <Password confirm/>}
        {login && <button type="button" className="link right" onClick={() => go("forgot")}>Quên mật khẩu?</button>}
        {register && <>
          <details><summary>Thông tin bổ sung (không bắt buộc)</summary>
            <label>Số điện thoại<input type="tel" name="phone" maxLength="20" autoComplete="tel"/></label>
            <label>Ngày sinh<input type="date" name="birthDate" max={new Date().toLocaleDateString("sv-SE")}/></label>
            <label>Giới tính<select name="gender"><option value="">Không cung cấp</option><option>Nam</option><option>Nữ</option><option>Khác</option></select></label>
            <label>Ảnh đại diện (liên kết HTTPS)<input type="url" pattern="https://.+" name="avatarUrl" maxLength="500" placeholder="https://…"/></label>
          </details>
          <label className="terms"><input type="checkbox" name="acceptTerms"/>Tôi đồng ý với điều khoản sử dụng</label>
        </>}
        {error && <div role="alert">{error}</div>}
        {inactive && <button type="button" className="link" onClick={() => {
          const time = Date.now();
          setSent(Number(sessionStorage.getItem("otp:" + target.username)) || time - 60000);
          setNow(time);
          setWrong(0);
          go("verify", preview ? "Mã thử nghiệm: 123456" : "");
        }}>Tới bước xác thực</button>}
        <button className="primary" disabled={otp && (!remaining || wrong >= 5)}>
          {busy ? "Đang xử lý…" : forgot ? "Gửi mã xác thực" : register ? "Đăng ký" : titles[page]}
        </button>
        <footer>{login ? "Chưa có tài khoản? " : register ? "Đã có tài khoản? " : ""}
          <button className="link" type="button" onClick={() => go(login ? "register" : "login")}>
            {login ? "Đăng ký ngay" : register ? "Đăng nhập" : "Quay lại đăng nhập"}
          </button>
        </footer>
      </fieldset>
    </form>
  </main>;
}
