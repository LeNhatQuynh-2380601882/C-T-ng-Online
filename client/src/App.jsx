import { useEffect, useRef, useState } from "react";
import RoomsPage from "./pages/RoomsPage";
import PlaceholderPage from "./pages/PlaceholderPage";
import LoginPage from "./pages/LoginPage";
import RegisterPage from "./pages/RegisterPage";
import ForgotPasswordPage from "./pages/ForgotPasswordPage";
import ProfilePage from "./pages/ProfilePage";
import {
  authApi,
  clearAuthSession,
  DEFAULT_AVATAR_URL,
  GAME_HEARTBEAT_INTERVAL_MS,
  getStoredToken,
  getStoredUser,
} from "./services/api/authApi";
import "../style.css";

const mainPages = [
  { href: "#home", title: "Trang chủ" },
  { href: "#rooms", title: "Phòng chơi" },
  { href: "#game", title: "Ván cờ" },
  { href: "#saved", title: "Ván đã lưu" },
];

const authPages = [
  { href: "#login", title: "Đăng nhập" },
  { href: "#register", title: "Đăng ký" },
  { href: "#forgot-password", title: "Quên mật khẩu" },
  { href: "#profile", title: "Hồ sơ cá nhân" },
];

const allPages = [...mainPages, ...authPages];

function currentPage() {
  return allPages.find((page) => page.href === window.location.hash) ?? mainPages[0];
}

export default function App() {
  const [active, setActive] = useState(currentPage);
  const [user, setUser] = useState(() => (getStoredToken() ? getStoredUser() : null));
  const heartbeatTimerRef = useRef(null);
  const heartbeatInFlightRef = useRef(false);

  function stopGameHeartbeat() {
    if (heartbeatTimerRef.current !== null) {
      clearInterval(heartbeatTimerRef.current);
      heartbeatTimerRef.current = null;
    }
    heartbeatInFlightRef.current = false;
  }

  function navigateTo(hash) {
    if (window.location.hash !== hash) {
      window.location.hash = hash;
    } else {
      setActive(currentPage());
    }
  }

  useEffect(() => {
    const navigate = () => setActive(currentPage());
    window.addEventListener("hashchange", navigate);
    return () => window.removeEventListener("hashchange", navigate);
  }, []);

  // Heartbeat 5 phút/lần chỉ khi đã đăng nhập và đang ở màn hình chơi cờ (#game), tránh trùng lặp timer
  useEffect(() => {
    stopGameHeartbeat();

    const isPlayingScreen = active.href === "#game";
    if (!user || !isPlayingScreen || !getStoredToken()) {
      return undefined;
    }

    let cancelled = false;

    async function sendHeartbeat() {
      if (cancelled || heartbeatInFlightRef.current || !getStoredToken()) {
        return;
      }
      heartbeatInFlightRef.current = true;
      try {
        await authApi.ping();
      } catch (err) {
        if (!cancelled && err?.response?.status === 401) {
          stopGameHeartbeat();
          clearAuthSession();
          setUser(null);
          navigateTo("#login");
        }
      } finally {
        heartbeatInFlightRef.current = false;
      }
    }

    heartbeatTimerRef.current = setInterval(sendHeartbeat, GAME_HEARTBEAT_INTERVAL_MS);

    return () => {
      cancelled = true;
      stopGameHeartbeat();
    };
  }, [Boolean(user), active.href]);

  async function handleLogout() {
    stopGameHeartbeat();
    try {
      if (getStoredToken()) {
        await authApi.logout();
      }
    } catch {
      // Vẫn xóa phiên cục bộ ngay cả khi token đã hết hạn
    } finally {
      clearAuthSession();
      setUser(null);
      navigateTo("#login");
    }
  }

  function renderPage() {
    switch (active.href) {
      case "#rooms":
        return <RoomsPage />;
      case "#login":
        return <LoginPage onLoginSuccess={setUser} onNavigate={navigateTo} />;
      case "#register":
        return <RegisterPage onNavigate={navigateTo} />;
      case "#forgot-password":
        return <ForgotPasswordPage onNavigate={navigateTo} />;
      case "#profile":
        return user ? (
          <ProfilePage
            user={user}
            onUserUpdated={setUser}
            onLogout={() => setUser(null)}
            onNavigate={navigateTo}
          />
        ) : (
          <LoginPage onLoginSuccess={setUser} onNavigate={navigateTo} />
        );
      default:
        return <PlaceholderPage />;
    }
  }

  return (
    <main>
      <h1>Cờ Tướng Online</h1>

      <nav aria-label="Điều hướng chính">
        {mainPages.map((page) => (
          <a
            key={page.href}
            href={page.href}
            aria-current={page.href === active.href ? "page" : undefined}
          >
            {page.title}
          </a>
        ))}

        {user ? (
          <>
            <a
              href="#profile"
              aria-current={active.href === "#profile" ? "page" : undefined}
              className="user-pill"
            >
              <img
                src={user.avatarUrl || DEFAULT_AVATAR_URL}
                alt=""
                className="nav-avatar"
                onError={(e) => {
                  e.currentTarget.src = DEFAULT_AVATAR_URL;
                }}
              />
              <span>{user.fullName || user.username}</span>
            </a>
            <button type="button" className="btn-secondary" onClick={handleLogout}>
              Đăng xuất
            </button>
          </>
        ) : (
          <>
            <a
              href="#login"
              aria-current={active.href === "#login" ? "page" : undefined}
            >
              Đăng nhập
            </a>
            <a
              href="#register"
              aria-current={active.href === "#register" ? "page" : undefined}
            >
              Đăng ký
            </a>
          </>
        )}
      </nav>

      <section>
        <h2>{active.title}</h2>
        {renderPage()}
      </section>
    </main>
  );
}
