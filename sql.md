### SQL

#### users(유저 정보)

- **uid (varchar) - 유저 id (PK)**
- nickname (varchar) - 유저 닉네임
- id (varchar) - 유저 id
- pw (varchar) - 유저 pw

#### game_histories(게임 히스토리)

- **gid (int) - 게임 id (PK)**
- uid (varchar) - 유저 id (FK/PK)
- score (int) - 점수

### Redis

#### game_data

- **gid (int) - 게임 id**
- uid (varchar) - 유저 id
- score (int) - 점수

### MongoDB

#### game_log

- logs
{
    who(string/id),
    when(string/datetime), where(x,y), what
}