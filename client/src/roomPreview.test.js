import { test } from "node:test";
import assert from "node:assert/strict";
import { simulate } from "./roomPreview.js";

test("private room, invite, ready, leave and close", async () => {
  const store = new Map();
  globalThis.localStorage = { getItem: key => store.get(key) ?? null, setItem: (key, value) => store.set(key, value) };
  const host = (path, data) => simulate({ username: "host", userId: 1 }, path, data);
  const guest = (path, data) => simulate({ username: "guest", userId: 2 }, path, data);
  const room = await host("/rooms", { name: "Kỳ đài", isPrivate: true, password: "1234" });
  const path = "/rooms/" + room.code;
  assert.equal((await guest("/rooms")).some(r => r.code === room.code), false);
  await assert.rejects(guest(path + "/join", { password: "0000" }), /Mật khẩu/);
  await guest(path + "/join", { password: "1234" });
  assert.equal((await host(path)).guestUsername, "guest");
  await guest(path + "/ready", { ready: true });
  assert.equal((await host(path)).guestReady, true);
  await guest(path + "/leave", {});
  assert.equal((await host(path)).guestReady, false);
  await host(path + "/invite", { inviteeUserId: 2 });
  const [invite] = await guest("/invites/pending?userId=2");
  await guest("/invites/" + invite.id + "/accept", { userId: 2 });
  assert.equal((await host(path)).guestUsername, "guest");
  await host(path + "/close", {});
  await assert.rejects(guest(path), /đã đóng/);
});
