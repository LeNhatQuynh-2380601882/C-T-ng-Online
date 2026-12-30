import { useEffect, useRef, useState } from "react";

export default function RoomDialog({ kind, room, online, close, submit, busy, error }) {
  const ref = useRef(null);
  const [privateRoom, setPrivate] = useState(false);
  const [inviteId, setInviteId] = useState("");
  useEffect(() => {
    const dialog = ref.current;
    dialog.showModal();
    return () => dialog.close();
  }, []);
  const title = { create: "Tạo phòng", invite: "Mời bạn", join: "Vào phòng" }[kind];
  return <dialog className="room-dialog" ref={ref} aria-labelledby="modalTitle"
    onCancel={e => { e.preventDefault(); if (!busy) close(); }}>
    <form onSubmit={e => {
      e.preventDefault();
      submit(Object.fromEntries(new FormData(e.currentTarget)));
    }}>
      <div className="line"><h2 id="modalTitle">{title}</h2>
        <button className="plain" type="button" onClick={close} disabled={busy} aria-label="Đóng">×</button>
      </div>
      {kind === "create" && <>
        <label>Tên phòng<input name="name" placeholder="Đặt tên phòng từ 5 đến 50 ký tự" required minLength={5} maxLength={50}/></label>
        <fieldset><legend>Quyền truy cập</legend>
          {[false, true].map(p => <label key={String(p)}>
            <input type="radio" name="access" value={p ? "private" : "public"} checked={p === privateRoom} onChange={() => setPrivate(p)}/>
            <span>{p ? "Riêng tư" : "Công khai"}</span>
          </label>)}
        </fieldset>
        <label>Thời gian mỗi bên<select name="minutes" defaultValue="15">
          {[5,10,15,30].map(t => <option key={t} value={t}>{t} phút</option>)}
          <option value="">Không giới hạn</option>
        </select></label>
        <fieldset><legend>Bên của bạn</legend>
          {[["RED","Đỏ"],["BLACK","Đen"],["RANDOM","Ngẫu nhiên"]].map(([value, name]) =>
            <label key={value}><input name="colorMode" type="radio" value={value} defaultChecked={value === "RED"}/>
              <span>{name}</span></label>)}
        </fieldset>
      </>}
      {kind === "join" && <p>{room.name} · #{room.code}</p>}
      {(privateRoom || (kind === "join" && room.isPrivate)) &&
        <label>Mật khẩu phòng<input name="password" type="password" required autoComplete="off" placeholder="4–16 ký tự" minLength={4} maxLength={16}/></label>}
      {kind === "invite" && <>
        <p>Lời mời có hiệu lực trong 60 giây.</p>
        <strong>Trực tuyến trong trình duyệt này</strong>
        {online.length ? online.map(p => <button className="soft" key={p.userId} type="button"
          onClick={() => setInviteId(String(p.userId))}>{p.username} · #{p.userId}</button>) : <p>Chưa thấy người chơi ở tab khác.</p>}
        <label>ID người chơi<input type="number" name="invite" min="1" max={Number.MAX_SAFE_INTEGER} required
          placeholder="Nhập ID để mời bạn" value={inviteId} onChange={e => setInviteId(e.target.value)}/></label>
      </>}
      {error && <p role="alert">{error}</p>}
      <div className="actions"><button className="soft" type="button" disabled={busy} onClick={close}>Hủy</button>
        <button disabled={busy}>{busy ? "Đang xử lý…" : kind === "invite" ? "Gửi lời mời" : title}</button></div>
    </form>
  </dialog>;
}
