// Local fixtures shared between preview tabs. Never send these to the API.
const key = "cotuong.rooms.preview.v1";
const fixtures = [
  ["Khai cuộc đầu tuần", "LongVu", "CT8302", 15, "RED"],
  ["Cờ nhanh buổi tối", "MinhAnh", "MA7328", 5, "BLACK"],
  ["Kỳ đài Thăng Long", "SongMa", "TL8623", 30, "RANDOM"],
  ["Giao lưu người mới", "ThanhSon", "HN9632", 10, "RED"],
].map(([name, hostUsername, code, timeControlMinutes, colorMode]) => ({
  name, hostUsername, code, timeControlMinutes, colorMode, status: "WAITING", hostReady: true,
}));

async function digest(code, password) {
  const bytes = new TextEncoder().encode(code + password);
  return Array.from(new Uint8Array(await crypto.subtle.digest("SHA-256", bytes))).join(".");
}

export async function simulate(player, path, data) {
  const [, resource, id, action] = path.split("?")[0].split("/");
  const { rooms, invites } = JSON.parse(localStorage.getItem(key)) || { rooms: fixtures, invites: [] };
  const save = () => localStorage.setItem(key, JSON.stringify({ rooms, invites }));
  const pending = invites.filter(i => i.inviteeUserId === player.userId && i.until > Date.now());
  const invite = pending.find(i => i.id === id);
  if (resource === "invites") {
    if (id === "pending") return pending;
    if (!invite) throw Error("Lời mời đã hết hạn.");
    invite.until = 0;
    if (action === "decline") return save();
  }
  if (!id && !data) return rooms.filter(r => !r.guestUsername && !r.isPrivate && r.status === "WAITING");
  if (!id) {
    const code = crypto.randomUUID().slice(0, 6).toUpperCase();
    const { password, ...settings } = data;
    const room = { ...settings, code, hostUsername: player.username, status: "WAITING" };
    if (password) room.digest = await digest(code, password);
    rooms.unshift(room);
    save();
    return room;
  }
  const room = rooms.find(r => r.code === (invite?.roomCode || id));
  if (!room || room.status === "CLOSED") throw Error("Phòng đã đóng hoặc không tồn tại.");
  if (!action) return room;
  const host = room.hostUsername === player.username;
  switch (action) {
    case "invite":
      invites.push({ ...data, id: crypto.randomUUID(), roomName: room.name, roomCode: id, until: Date.now()+60000 });
      break;
    case "join":
    case "accept":
      if (room.guestUsername) throw Error("Phòng đã đầy.");
      if (!invite && room.isPrivate && room.digest !== await digest(id, data.password))
        throw Error("Mật khẩu phòng không đúng.");
      room.guestUsername = player.username;
      break;
    case "ready": room[host ? "hostReady" : "guestReady"] = data.ready; break;
    case "leave": room.guestUsername = null; room.guestReady = false; break;
    case "close": room.status = "CLOSED"; break;
    case "start": room.status = "PLAYING"; break;
  }
  save();
  return room;
}
