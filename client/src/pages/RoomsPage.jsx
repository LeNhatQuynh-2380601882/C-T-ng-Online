import { useEffect, useRef, useState } from "react";
import RoomDialog from "./RoomDialog";
import { preview, request, watchRoom } from "../roomApi";
import "../rooms.css";

const duration = r => r.timeControlMinutes ? r.timeControlMinutes + " phút" : "Không giới hạn";
const roomCode = () => new URL(location.href).searchParams.get("room")?.toUpperCase();
const valid = code => /^[A-Z0-9]{6}$/.test(code || "");
function setLink(code) {
  const url = new URL(location.href);
  if (code) url.searchParams.set("room", code);
  else url.searchParams.delete("room");
  history.replaceState(null, "", url);
}

function usePeers(player) {
  const [online, setOnline] = useState([]);
  useEffect(() => {
    if (!window.BroadcastChannel) return;
    const channel = new BroadcastChannel(preview ? "preview-lobby" : "lobby");
    const peers = new Map();
    function announce() {
      channel.postMessage(player);
      for (const [id, p] of peers) if (p.until < Date.now()) peers.delete(id);
      setOnline([...peers.values()]);
    }
    channel.onmessage = ({ data }) => {
      if (data.userId === player.userId) return;
      if (data.left) peers.delete(data.userId);
      else peers.set(data.userId, { ...data, until: Date.now() + 7000 });
      setOnline([...peers.values()]);
    };
    announce();
    const interval = setInterval(announce, 2000);
    return () => {
      clearInterval(interval);
      channel.postMessage({ ...player, left: true });
      channel.close();
    };
  }, [player]);
  return online;
}

export default function RoomsPage({ player }) {
  const [rooms, setRooms] = useState([]);
  const [invites, setInvites] = useState([]);
  const [room, setRoom] = useState(null);
  const [query, setQuery] = useState("");
  const [modal, setModal] = useState(null);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [offline, setOffline] = useState("");
  const [busy, setBusy] = useState(false);
  const [revision, refresh] = useState(0);
  const version = useRef(0);
  const peers = usePeers(player);
  const { userId, username } = player;
  const code = room?.code;
  const host = room?.hostUsername === username;
  const ready = host ? room?.hostReady : room?.guestReady;
  const search = query.trim();
  const api = (path, data) => request(player, path, data);
  const member = r => [r.hostUsername, r.guestUsername].includes(username);

  function dialog(kind, target) {
    setError("");
    setModal(kind ? { kind, target } : null);
  }

  function enter(next, message = "") {
    setOffline("");
    setLink(next?.code);
    setRoom(next);
    setQuery("");
    setNotice(message);
    dialog(null);
  }

  async function run(work) {
    if (busy) return;
    version.current++;
    setBusy(true);
    setError("");
    setNotice("");
    try { await work(); }
    catch (e) { setError(e.message); }
    finally {
      setBusy(false);
      refresh(n => n + 1);
    }
  }

  useEffect(() => {
    const linked = roomCode();
    if (!linked) return;
    if (!valid(linked)) {
      setLink(null);
      setError("Mã phòng phải gồm 6 chữ hoặc số.");
      return;
    }
    let cancelled = false;
    setBusy(true);
    api("/rooms/" + linked).then(r => {
      if (cancelled) return;
      if (r.status === "CLOSED") throw Error("Phòng đã đóng.");
      if (member(r)) enter(r);
      else {
        setLink(null);
        if (r.guestUsername || r.status !== "WAITING") throw Error("Phòng hiện không còn chỗ.");
        dialog("join", r);
      }
    }).catch(e => {
      if (!cancelled) { setError(e.message); setLink(null); }
    }).finally(() => { if (!cancelled) setBusy(false); });
    return () => { cancelled = true; };
  }, []);

  useEffect(() => {
    if (busy) return;
    let disposed = false;
    let loading = false;
    const generation = version.current;
    async function load() {
      if (loading || disposed) return;
      loading = true;
      const stale = () => disposed || generation !== version.current;
      try {
        if (code) {
          const next = await api("/rooms/" + code);
          if (stale()) return;
          if (next.status === "CLOSED" || !member(next)) return enter(null, "Phòng đã đóng hoặc bạn đã rời phòng.");
          if (room.guestUsername !== next.guestUsername) {
            setNotice(next.guestUsername ? next.guestUsername + " đã vào phòng." : room.guestUsername + " đã rời phòng.");
            if (next.guestUsername) dialog(null);
          }
          setRoom(next);
        } else {
          const [list, pending] = await Promise.all([
            request(player, "/rooms", undefined, search),
            api("/invites/pending?userId=" + userId),
          ]);
          if (stale()) return;
          setRooms(preview ? list.filter(r => (r.name + " " + r.code).toLowerCase().includes(search.toLowerCase())) : list);
          setInvites(pending);
        }
        setOffline("");
      } catch (e) {
        if (stale()) return;
        if (code && /đã đóng|không còn tồn tại/.test(e.message)) enter(null, "Phòng đã đóng.");
        else setOffline(e.message);
      } finally {
        loading = false;
      }
    }
    const initial = setTimeout(load, search ? 250 : 0);
    const interval = setInterval(load, 4000);
    window.addEventListener("focus", load);
    return () => {
      disposed = true;
      window.removeEventListener("focus", load);
      clearTimeout(initial);
      clearInterval(interval);
    };
  }, [code, room?.guestUsername, search, revision, busy]);

  useEffect(() => watchRoom(code, () => refresh(n => n + 1)), [code]);

  function join(r, password) {
    if (member(r)) return enter(r);
    if (r.status !== "WAITING" || r.guestUsername) throw Error("Phòng đã đầy hoặc đã đóng.");
    if (r.isPrivate && !password) return dialog("join", r);
    return api("/rooms/" + r.code + "/join", { guestUserId: userId, password }).then(next => enter(next));
  }

  function submit(data) {
    run(async () => {
      if (modal.kind === "join") return join(modal.target, data.password);
      if (modal.kind === "invite") {
        const inviteeUserId = Number(data.invite);
        if (inviteeUserId === userId) throw Error("Hãy chọn người chơi khác.");
        await api("/rooms/" + code + "/invite", { hostUserId: userId, inviteeUserId });
        dialog(null);
        setNotice("Đã gửi lời mời tới người chơi #" + inviteeUserId + ".");
        return;
      }
      if (data.name.trim().length < 5) throw Error("Tên phòng cần ít nhất 5 ký tự.");
      if (data.password && !data.password.trim()) throw Error("Mật khẩu không được chỉ gồm khoảng trắng.");
      enter(await api("/rooms", {
        hostUserId: userId, name: data.name.trim(), isPrivate: data.access === "private",
        password: data.password, timeControlMinutes: Number(data.minutes) || null, colorMode: data.colorMode,
      }), "Đã tạo phòng. Mời bạn cùng chơi!");
    });
  }

  function action(type, payload) {
    run(async () => {
      const next = await api("/rooms/" + code + "/" + type, payload);
      if (type === "leave" || type === "close") enter(null, host ? "Đã đóng phòng." : "Bạn đã rời phòng.");
      else setRoom(next);
    });
  }

  function respond(id, accept) {
    run(async () => {
      const next = await api("/invites/" + id + (accept ? "/accept" : "/decline"), { userId });
      if (accept) enter(next);
      else setInvites(old => old.filter(i => i.id !== id));
    });
  }

  function seat(isHost) {
    const name = isHost ? room.hostUsername : room.guestUsername;
    const isReady = isHost ? room.hostReady : room.guestReady;
    const side = room.colorMode === "RANDOM" ? "?" : (room.colorMode === "RED") === isHost ? "帥" : "將";
    return <div className="seat">
      <span className={"piece " + (side === "帥" ? "red" : "")}>{side}</span>
      <small>{isHost ? "Chủ phòng" : "Khách"} · {side === "?" ? "Ngẫu nhiên" : side === "帥" ? "Đỏ" : "Đen"}</small>
      <h3>{name || "Chờ đối thủ…"}{name === username && " (bạn)"}</h3>
      {name && <span className={isReady ? "green" : ""}>{isReady ? "✓ Sẵn sàng" : "Chưa sẵn sàng"}</span>}
    </div>;
  }

  return <div className="lobby">
    <div className="line heading">
      <div><small>{preview && "XEM THỬ · "}{username} · ID {userId}</small>
        <h2>{room ? room.name : "Sảnh phòng chơi"}</h2></div>
      {!room && <button disabled={busy} onClick={() => dialog("create")}>＋ Tạo phòng</button>}
    </div>
    {offline && <p role="alert">{offline}</p>}
    {error && !modal && <p role="alert">{error}</p>}
    {notice && <p role="status">{notice}</p>}
    {room ? <div className="panel waiting">
      <div className="line"><strong>#{code} · {room.isPrivate ? "Riêng tư" : "Công khai"} · {duration(room)}</strong>
        <button className="soft" onClick={() => run(async () => {
          try { await navigator.clipboard.writeText(location.href); setNotice("Đã sao chép liên kết phòng."); }
          catch { setNotice("Liên kết phòng: " + location.href); }
        })}>Sao chép liên kết</button>
      </div>
      <div className="seats">{seat(true)}<b>VS</b>{seat(false)}</div>
      {room.status === "PLAYING" ? <p role="status">Ván đấu đã bắt đầu.</p> :
        <div className="actions">
          <button className="plain" disabled={busy} onClick={() => host ? action("close", { hostUserId: userId }) : action("leave", { userId })}>
            {host ? "Đóng phòng" : "Rời phòng"}</button>
          {host && !room.guestUsername && <button className="soft" onClick={() => dialog("invite")}>Mời bạn trực tuyến</button>}
          <button disabled={busy} onClick={() => action("ready", { userId, ready: !ready })}>{ready ? "Hủy sẵn sàng" : "Sẵn sàng"}</button>
          {host && room.guestUsername && room.hostReady && room.guestReady &&
            <button disabled={busy} onClick={() => action("start", { hostUserId: userId })}>Bắt đầu ván</button>}
        </div>}
    </div> : <>
      {invites.map(i => <div className="line panel invitation" key={i.id}>
        <strong>Lời mời · {i.roomName} #{i.roomCode}</strong>
        <div><button disabled={busy} className="plain" onClick={() => respond(i.id, false)}>Từ chối</button>
          <button disabled={busy} onClick={() => respond(i.id, true)}>Chấp nhận</button></div>
      </div>)}
      <form className="finder" onSubmit={e => {
        e.preventDefault();
        if (valid(search.toUpperCase())) run(async () => join(await api("/rooms/" + search.toUpperCase())));
      }}>
        <input type="search" aria-label="Tìm phòng" placeholder="Tìm tên phòng hoặc nhập mã 6 ký tự" value={query} onChange={e => setQuery(e.target.value)} />
        <button className="soft" disabled={busy || !valid(search.toUpperCase())}>Vào bằng mã</button>
      </form>
      <div className="line count"><strong>Phòng công khai ({rooms.length})</strong><small>{offline ? "Mất kết nối" : "Tự cập nhật mỗi 4 giây"}</small></div>
      <div className="room-list">{rooms.map(r => <article className="panel" key={r.code}>
        <div className="line"><span>#{r.code}</span><span className="green">● Còn chỗ</span></div>
        <h3>{r.name}</h3>
        <div className="owner">{r.hostUsername}</div>
        <div className="line"><span>{duration(r)} · 1/2</span>
          <button disabled={busy} onClick={() => run(() => join(r))}>{member(r) ? "Trở lại" : "Vào phòng"}</button></div>
      </article>)}</div>
      {!rooms.length && !offline && <p>{search ? "Không có phòng công khai phù hợp. Với phòng riêng, hãy nhập mã và chọn Vào bằng mã." : "Chưa có phòng công khai. Hãy tạo phòng để bắt đầu."}</p>}
    </>}
    {modal && <RoomDialog {...{ busy, error, submit }} kind={modal.kind} room={modal.target}
      online={peers} close={() => dialog(null)} />}
  </div>;
}
