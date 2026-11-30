'''Local patrol goals computed from world snapshots; no game process access.'''

from __future__ import annotations
from collections import deque

class PatrolPlanner:
    """Keep one reachable goal until arrival, then prefer unexplored grid areas.

    ``next_goal(world, now)`` returns an ``(x, y)`` tuple or ``None``. ``now``
    should use the controller's monotonic clock. The caller owns movement and
    must report a stalled destination with ``mark_failed(goal, now)``.
    Static walls and live occupants are snapshot data, so native pathfinding
    remains responsible for the actual route and final collision check.
    """

    def __init__(self, min_steps=3, max_steps=10, failure_cooldown=45.0):
        if 1 <= min_steps:
            if not min_steps <= max_steps <= 30:
                raise ValueError('巡逻步数范围无效')
        if failure_cooldown <= 0:
            raise ValueError('巡逻失败冷却必须大于零')
        self.min_steps = int(min_steps)
        self.max_steps = int(max_steps)
        self.failure_cooldown = float(failure_cooldown)
        self.reset(None)

    def reset(self, map_id):
        self.map_id = map_id
        self._goal = None
        self._visited = {}
        self._chosen = {}
        self._failed = {}
        self._turn = 0

    def mark_failed(self, goal, now):
        if goal is None:
            return
        point = tuple(map(int, goal))
        if len(point) != 2:
            raise ValueError('巡逻目标必须包含两个坐标')
        self._failed[point] = float(now) + self.failure_cooldown
        if self._goal == point:
            self._goal = None

    @staticmethod
    def _area(point):
        return point[0] // 4, point[1] // 4

    @staticmethod
    def _occupants(world, position):
        occupied = set()
        for obj in world.get('objects', ()):
            if obj.get('id') == world.get('handler') or obj.get('type') == 3:
                continue
            if obj.get('status') in (12, 13, 14):
                continue
            if obj.get('type') != 0:
                if obj.get('hp', 0) <= 0:
                    continue
            occupied.add((int(obj['x']), int(obj['y'])))
        occupied.discard(position)
        return occupied

    def next_goal(self, world, now):
        now = float(now)
        if world['map_id'] != self.map_id:
            self.reset(world['map_id'])
        self._failed = {point: until for point, until in self._failed.items() if until > now}
        position = int(world['x']), int(world['y'])
        width, height = int(world['width']), int(world['height'])
        if 0 <= position[0] < width:
            if not 0 <= position[1] < height:
                raise ValueError('当前坐标超出地图范围')
        self._visited[self._area(position)] = now
        if self._goal == position:
            self._goal = None
        minx, miny = max(1, position[0] - self.max_steps), max(1, position[1] - self.max_steps)
        maxx = min(width - 2, position[0] + self.max_steps)
        maxy = min(height - 2, position[1] + self.max_steps)
        if minx > maxx or miny > maxy:
            self._goal = None
            return
        grid = world['map_blocked']
        if hasattr(grid, 'read_rect'):
            walls = set(grid.read_rect(minx, miny, maxx, maxy))
        else:
            walls = point
        blocked = walls | self._occupants(world, position) | set(self._failed)
        steps = {position: 0}
        queue = deque((position,))
        directions = ((0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1))
        while queue:
            x, y = queue.popleft()
            depth = steps[x, y]
            if depth >= self.max_steps:
                continue
            for dx, dy in directions:
                point = x + dx, y + dy
                if minx <= point[0] <= maxx:
                    if not miny <= point[1] <= maxy:
                        continue
                if point in steps or point in blocked:
                    continue
                if dx and dy:
                    if (x + dx, y) in blocked or (x, y + dy) in blocked:
                        continue
                steps[point] = depth + 1
                queue.append(point)
        if self._goal is not None and self._goal in steps and self._goal not in blocked:
            return self._goal
        self._goal = None
        candidates = [point for point, count in steps.items() if self.min_steps <= count if count <= self.max_steps]
        if not candidates:
            return
        preferred = directions[self._turn * 3 % len(directions)]
        def rank(point):
            last_visit = self._visited.get(self._area(point))
            dx, dy = point[0] - position[0], point[1] - position[1]
            return last_visit is not None, last_visit if last_visit is not None else -1, self._chosen.get(point, -1), -steps[point], -(dx * preferred[0] + dy * preferred[1]), point

        self._goal = min(candidates, key=rank)
        self._chosen[self._goal] = now
        self._turn += 1
        for history in self._visited, self._chosen:
            if len(history) > 4096:
                oldest = sorted(history, key=history.get)[:len(history) - 3072]
                for point in oldest:
                    del history[point]
        return self._goal


