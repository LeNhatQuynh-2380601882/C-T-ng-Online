const { createInitialBoard } = require('./gameEngine');

const rooms = {};

function joinOrCreateRoom(socket, roomId) {
  if (!rooms[roomId]) {
    rooms[roomId] = {
      id: roomId,
      players: [],
      board: createInitialBoard(),
      turn: 'RED',
      status: 'WAITING'
    };
  }

  const room = rooms[roomId];
  if (room.players.length >= 2) {
    return { error: 'Phòng đã đủ 2 người chơi!' };
  }

  const side = room.players.length === 0 ? 'RED' : 'BLACK';
  room.players.push({ id: socket.id, side });
  socket.join(roomId);

  if (room.players.length === 2) {
    room.status = 'PLAYING';
  }

  return { room, side };
}

module.exports = { rooms, joinOrCreateRoom };
