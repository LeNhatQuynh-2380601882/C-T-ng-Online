const express = require('express');
const http = require('http');
const { Server } = require('socket.io');
const cors = require('cors');
const { rooms, joinOrCreateRoom } = require('./roomManager');
const { isValidMove } = require('./gameEngine');
const { ping } = require('./db');

const app = express();
app.use(cors());
app.get('/api/health', async (req, res) => {
  try {
    const db = await ping();
    res.json({ status: 'UP', db });
  } catch (err) {
    console.error('Health check loi:', err.message);
    res.status(503).json({ status: 'DOWN', db: 0 });
  }
});

const server = http.createServer(app);
const io = new Server(server, {
  cors: { origin: '*' }
});

io.on('connection', (socket) => {
  console.log('Người chơi kết nối:', socket.id);

  // Vào phòng
  socket.on('join_room', (roomId) => {
    const result = joinOrCreateRoom(socket, roomId);
    if (result.error) {
      socket.emit('error_msg', result.error);
      return;
    }

    socket.emit('joined', { side: result.side, room: result.room });
    io.to(roomId).emit('update_game', result.room);
  });

  // Xử lý nước đi
  socket.on('make_move', ({ roomId, from, to }) => {
    const room = rooms[roomId];
    if (!room || room.status !== 'PLAYING') return;

    const player = room.players.find(p => p.id === socket.id);
    if (!player || player.side !== room.turn) return;

    if (isValidMove(room.board, from, to, room.turn)) {
      // Cập nhật bàn cờ
      room.board[to.r][to.c] = room.board[from.r][from.c];
      room.board[from.r][from.c] = '.';
      room.turn = room.turn === 'RED' ? 'BLACK' : 'RED';

      io.to(roomId).emit('update_game', room);
    } else {
      socket.emit('error_msg', 'Nước đi không hợp lệ!');
    }
  });

  socket.on('disconnect', () => {
    console.log('Ngắt kết nối:', socket.id);
  });
});

server.listen(3000, () => {
  console.log('Server Cờ Tướng chạy tại http://localhost:3000');
});
