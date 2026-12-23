using System.Collections.Generic;
using UnityEngine;

namespace Musasabi
{
    /// <summary>
    /// NPC の頭脳。人間と同じ「左右のスティックとZR」だけを出力するので、出せる速さも曲がり方もプレイヤーと同じ。
    /// 近くは走って集め、遠くは木に登って滑空する。
    /// </summary>
    public sealed class NpcBrain : IArmInputSource
    {
        enum Goal { Collect, Return, Chase }
        readonly Squirrel _s; readonly SquirrelMotor _m;
        readonly float _tempo, _aggression, _sway; readonly int _greed;
        Goal _goal; Vector3 _target; Squirrel _prey; float _think, _t, _stuckT, _dodge, _dodgeYaw, _throwAt, _climbT, _giveUp; Vector3 _stuckPos; int _tree = -1; bool _launching; float _launchT, _yaw;
        readonly Dictionary<int, float> _badTree = new Dictionary<int, float>();
        NavGrid.Field _field; float _best, _bestT, _groundUntil, _glideYaw, _climbDodge; bool _onTree;
        readonly Dictionary<Vector3, float> _badAcorn = new Dictionary<Vector3, float>();
        Squirrel _hunt; float _huntAt, _huntUntil, _huntField, _idle; int _lastCarry; readonly float _skill;
        static NavGrid Nav => NavGrid.Get();
        public float ViewYaw => _yaw;
        public string Debug => $"{_goal} carry={_s.Carry} tree={_tree} st={_m.State} d={Vector3.Distance(_target, _s.transform.position):0} to=({_target.x:0},{_target.y:0},{_target.z:0}) cost={(_field != null ? _field.Cost(_s.transform.position) : -1f):0}{(_groundUntil > _t ? " walk" : "")}";

        public NpcBrain(Squirrel s)
        {
            _s = s; _m = s.Motor; int k = s.InitSlot & 3;                      // 性格: のんびり / 食いしんぼう / けんかっ早い
            _tempo = new[] { 0.46f, 0.52f, 0.47f, 0.43f }[k]; _aggression = new[] { 0.4f, 0.15f, 0.30f, 0.75f }[k]; _greed = new[] { 6, 8, 6, 5 }[k]; _sway = k * 1.7f; _skill = s.Motor.Tuning.NpcSkill; _tempo *= 1f + (1f - _skill) * 0.4f; _huntAt = Random.Range(35f, 70f); _yaw = s.transform.eulerAngles.y;
        }

        public ArmInput Read(float dt)
        {
            _t += dt; var a = new ArmInput(); if (!MatchManager.IsPlaying) return a;
            if ((_think -= dt) <= 0f) { _think = Random.Range(0.35f, 0.6f); Think(); }
            Vector3 pos = _s.transform.position; Vector3 to = _target - pos; to.y = 0; float dist = to.magnitude;
            // 弱めの設定では、拾ったあとに少しきょろきょろする
            if (_s.Carry > _lastCarry && Random.value < (1f - _skill) * 1.5f) _idle = Random.Range(0.4f, 1.3f); _lastCarry = _s.Carry; if (_idle > 0f) { _idle -= dt; if (_m.State == MoveState.Ground) return a; }
            TryThrow(ref a, pos);
            switch (_m.State)
            {
                case MoveState.Air: Glide(ref a, pos, dist); break;
                case MoveState.Climb: Climb(ref a, dt, to); break;
                case MoveState.Vine: a.Left = new Vector2(0, Mathf.Sin(_t * 3f)); a.Right = a.Left; if (_m.StateTime > 1.6f && Vector3.Dot(_m.Velocity, to) > 0f || _m.StateTime > 4f) { a.Left = new Vector2(-1, 0); a.Right = new Vector2(1, 0); } break;
                case MoveState.Stun: break;
                default: Run(ref a, dt, pos, dist); break;
            }
            return a;
        }

        // ------------------------------------------------------------ 目的を決める

        void Think()
        {
            Vector3 pos = _s.transform.position; float left = MatchManager.Instance.TimeLeft; float home = Vector3.Distance(pos, _s.NestPos);
            bool late = left < home / 11f + 9f; if (_s.Carry > 0 && (_s.Carry >= _greed || late || (_goal == Goal.Return && home < 90f))) { SetGoal(Goal.Return, _s.NestPos, Nav.Nest(_s.Slot)); return; }
            // ときどき、荷物をたくさん抱えた相手を探して狩りに行く。けんかっ早いほど頻繁
            if (_s.Carry >= 2 && _t > _huntAt && !AcornField.Instance.Raining)
            {
                _huntAt = _t + Random.Range(45f, 80f) / (0.55f + _aggression); Squirrel best = null; float bs = 0f; foreach (var o in Squirrel.All) { if (o == _s || o.State == MoveState.Stun) continue; float sc = 12f + o.Carry * 9f + o.Banked * 0.6f - Vector3.Distance(o.transform.position, pos) * 0.16f; if (sc > bs) { bs = sc; best = o; } }
                _hunt = best; _huntUntil = _t + 26f; _huntField = 0f;
            }
            if (_hunt && (_t > _huntUntil || _s.Carry <= 0 || _hunt.State == MoveState.Stun)) _hunt = null;
            if (_hunt)
            {
                Vector3 hp = _hunt.transform.position; if ((hp - pos).sqrMagnitude < 45f * 45f) { SetGoal(Goal.Chase, hp, null); return; }
                if (_t > _huntField) { _huntField = _t + 1.5f; SetGoal(Goal.Chase, hp, Nav.To(hp, pos)); } return;
            }
            // 荷物を持った相手が近く、手元に弾があれば追う
            if (_s.Carry > 0 && _s.Carry < _greed)
            {
                Squirrel best = null; float bs = 0f; foreach (var o in Squirrel.All) { if (o == _s || o.State == MoveState.Stun) continue; float d = Vector3.Distance(o.transform.position, pos); if (d > 85f) continue; float sc = _aggression * (0.5f + o.Carry * 0.22f) * (1.15f - d / 85f); if (sc > bs) { bs = sc; best = o; } }
                if (best && bs > 0.30f && _giveUp <= -5f) { _prey = best; _giveUp = 8f; }   // 追うのは8秒まで。諦めたら少し間を置く
            }
            _giveUp -= 0.5f; if (_prey && _giveUp > 0f && _prey.State != MoveState.Stun && _s.Carry > 0) { SetGoal(Goal.Chase, _prey.transform.position, null); return; } _prey = null;
            // 近くて、まわりにも多く落ちている場所を選ぶ。遠回りが過ぎる物と、木の上や洞窟の中の物は避ける
            var list = new List<Vector3>(AcornField.Instance.Available()); Vector3 pick = _s.NestPos; NavGrid.Field field = null;
            for (int tries = 0; tries < 3; tries++)
            {
                float cost = 1e9f; bool found = false;
                foreach (var p in list)
                {
                    float d = Vector3.Distance(p, pos); bool rain = AcornField.Instance.Raining && (p - MapInfo.Instance.GiantTree).sqrMagnitude < 75f * 75f; if (d > (rain ? 340f : 260f)) continue; if (_badAcorn.TryGetValue(p, out float until) && _t < until) continue; float hang = p.y - Nav.Height(p); if (hang > 4.5f || hang < -4.5f) continue; float c = d + Mathf.Max(0f, p.y - pos.y) * 1.5f - (rain ? 240f : 0f); int n = 0; if (d < 160f) foreach (var q in list) if ((q - p).sqrMagnitude < 500f) n++;
                    c -= Mathf.Min(n, 5) * 9f; foreach (var o in Squirrel.All) if (o != _s && (o.transform.position - p).sqrMagnitude < d * d * 0.4f) c += 26f; if (_goal == Goal.Collect && (p - _target).sqrMagnitude < 4f) c -= 14f; c += Vector3.Distance(p, _s.NestPos) * 0.12f * _s.Carry; if (c < cost) { cost = c; pick = p; found = true; }
                }
                if (!found) { pick = _s.NestPos; field = Nav.Nest(_s.Slot); break; }
                if (_goal == Goal.Collect && _field != null && _field.Known(pos) && (pick - _target).sqrMagnitude < 0.01f) { field = _field; break; }
                field = Nav.To(pick, pos); if (field.Cost(pos) < Vector3.Distance(pick, pos) * 2.2f + 50f) break; _badAcorn[pick] = _t + 30f;
            }
            SetGoal(Goal.Collect, pick, field);
        }
        void SetGoal(Goal g, Vector3 t, NavGrid.Field f)
        {
            if (g != _goal || (t - _target).sqrMagnitude > 1f) { if (g != _goal || (t - _target).sqrMagnitude > 900f) _tree = -1; _best = 1e9f; _bestT = _t; } _goal = g; _target = t; _field = f;
            if (f == null) return; Vector3 pos = _s.transform.position; if (_m.State == MoveState.Air) Nav.BestGlide(pos, f, out _glideYaw);
            // 目的地に近づけていなければ、しばらく木を使わず地面の道だけで進む。それでも駄目などんぐりは諦める
            float c = f.Cost(pos); if (c < _best - 8f) { _best = c; _bestT = _t; } if (_t - _bestT < 9f) return; _bestT = _t; _best = c; _tree = -1; if (_goal == Goal.Collect && _groundUntil > _t) _badAcorn[_target] = _t + 45f; _groundUntil = _t + 16f;
        }

        // ------------------------------------------------------------ 走る

        void Run(ref ArmInput a, float dt, Vector3 pos, float dist)
        {
            Vector3 goal = _field != null ? _field.Ahead(pos, 4) : _target; _launching = false;
            // 遠いときは木に登って滑空する。着地点から先まで含めて、歩くより早い木があるときだけ
            if (_field != null && dist > 55f && _t > _groundUntil) { if (_tree < 0 && (_treeThink -= dt) <= 0f) { _treeThink = 1.2f; _tree = PickTree(pos, _field); } if (_tree >= 0) goal = MapInfo.Instance.Trees[_tree].Pos; }
            else _tree = -1;
            // 巨木の根や枝など、地面より高い所にいるときは、外へ向かって跳び降りて滑空する
            if (_field != null && pos.y > Nav.Height(pos) + 5f)
            {
                _tree = -1; Vector3 o = pos - MapInfo.Instance.GiantTree; o.y = 0; Nav.BestGlide(pos, _field, out _glideYaw); Vector3 g = Quaternion.Euler(0, _glideYaw, 0) * Vector3.forward; if (o.magnitude < 30f) g = (g * 0.5f + o.normalized).normalized; goal = pos + g * 20f;
                if ((_hopT += dt) > 0.7f) { _hopT = 0f; _leapQueued = true; }
            }
            Vector3 d = goal - pos; d.y = 0; float want = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; if (_dodge > 0f) { _dodge -= dt; want += _dodgeYaw; } else want += Mathf.Sin(_t * 0.8f + _sway) * 5f;
            _yaw = Mathf.MoveTowardsAngle(_yaw, want, 420f * dt);
            // 進めていなければ跳んで抜ける
            if ((_stuckT += dt) > 1.5f) { if ((pos - _stuckPos).sqrMagnitude < 9f) { _dodge = Random.Range(0.8f, 1.6f); _dodgeYaw = Random.Range(60f, 130f) * (Random.value < 0.5f ? -1f : 1f); if (_tree >= 0) { _badTree[_tree] = _t + 25f; _tree = -1; } _leapQueued = true; } _stuckT = 0f; _stuckPos = pos; }
            float period = _tempo; float p = Mathf.Repeat(_t, period) / period; Vector2 back = new Vector2(Mathf.Sin(_t * 1.3f) * 0.12f, -1f).normalized;
            if (_leapQueued) { if ((_leapT += dt) > 0.22f) { a.Left = a.Right = back; if (_leapT > 0.36f) { _leapQueued = false; _leapT = 0f; } } return; }
            a.Left = p < 0.30f ? back : Vector2.zero; a.Right = p >= 0.5f && p < 0.80f ? back : Vector2.zero;
        }
        bool _leapQueued; float _leapT, _treeThink, _hopT;

        int PickTree(Vector3 pos, NavGrid.Field f)
        {
            var trees = MapInfo.Instance.Trees; int best = -1; float bc = f.Cost(pos) * 0.92f - 4f;
            for (int i = 0; i < trees.Length; i++)
            {
                if (_badTree.TryGetValue(i, out float until) && _t < until) continue; Vector3 t = trees[i].Pos; float d1 = Vector3.Distance(pos, t); if (d1 > 46f || Mathf.Abs(t.y - pos.y) > 7f || trees[i].Height < 9f) continue; float up = Mathf.Min(trees[i].Height * 0.75f, 16f);
                float c = d1 * 1.15f + up * 1.3f + 5f; if (c >= bc) continue; c += Nav.BestGlide(t + Vector3.up * (up + 2f), f, out _); if (c < bc) { bc = c; best = i; }
            }
            return best;
        }

        // ------------------------------------------------------------ 登る・飛び出す

        void Climb(ref ArmInput a, float dt, Vector3 to)
        {
            Vector3 pos = _s.transform.position; Vector3 n = _m.SurfaceNormal; bool first = _m.StateTime < dt * 1.5f;
            if (first) { _climbT = 0f; _launching = false; _onTree = !(Physics.SphereCast(pos + n * 1.1f, 0.35f, -n, out var w, 3.2f, SquirrelMotor.ClimbMask, QueryTriggerInteraction.Ignore) && w.collider.gameObject.layer == LayerMask.NameToLayer("Terrain")); }
            _climbT += dt; n.y = 0; n.Normalize();
            if (_field != null && (!_onTree || _tree < 0))
            {
                // 崖、または通りがかりにぶつかった木。道がこの上へ続くなら登り切り、違うならすぐ離れる
                Vector3 ahead = _field.Ahead(pos - n * 2f, 3); Vector3 way = ahead - pos; way.y = 0; bool over = !_onTree && Vector3.Dot(way.normalized, n) < -0.2f && Nav.Height(pos - n * 5f) > pos.y - 1.5f;
                if (over && _climbT < 15f) { float q = Mathf.Repeat(_t, _tempo * 0.85f) / (_tempo * 0.85f); a.Left = q < 0.30f ? Vector2.down : Vector2.zero; a.Right = q >= 0.5f && q < 0.80f ? Vector2.down : Vector2.zero; _launchT = 0f; return; }
                _launchT += dt; if (_launchT > 0.12f) { a.Left = new Vector2(-1, 0); a.Right = new Vector2(1, 0); } if (_launchT > 0.5f) _launchT = 0f; _dodge = 0.9f; _dodgeYaw = Vector3.Dot(Vector3.Cross(Vector3.up, n), way) >= 0f ? 45f : -45f; return;
            }
            if (_field != null) { Nav.BestGlide(pos + n * 2f, _field, out _glideYaw); to = Quaternion.Euler(0, _glideYaw, 0) * Vector3.forward * to.magnitude; } Vector3 dir = to.normalized;
            Physics.Raycast(_s.transform.position + n * 1.2f, Vector3.down, out var g, 80f, SquirrelMotor.SolidMask, QueryTriggerInteraction.Ignore); float h = g.collider ? g.distance : 80f; float facing = Vector3.Dot(n, dir); float need = Mathf.Clamp(to.magnitude * 0.17f, 9f, 17f);
            bool tall = h > need || _climbT > 6.5f; bool go = (tall && facing > 0.62f) || _climbT > 9f;
            if (_launching || go) { _launching = true; _launchT += dt; if (_launchT > 0.16f) { a.Left = new Vector2(-1, 0); a.Right = new Vector2(1, 0); } if (_launchT > 0.6f) { _launching = false; _launchT = 0f; } return; }
            _launchT = 0f; float p = Mathf.Repeat(_t, _tempo * 0.9f) / (_tempo * 0.9f); Vector3 up = Vector3.up, right = -Vector3.Cross(n, up).normalized; float side = facing > 0.62f ? 0f : Mathf.Sign(Vector3.Dot(right, dir) + 1e-4f);
            // 目的地側の面へ回り込みながら登る
            Vector2 k = new Vector2(-side * (h > need * 0.6f ? 1.1f : 0.5f), tall ? -0.25f : -1f).normalized; a.Left = p < 0.30f ? k : Vector2.zero; a.Right = p >= 0.5f && p < 0.80f ? k : Vector2.zero;
        }

        // ------------------------------------------------------------ 滑空

        void Glide(ref ArmInput a, Vector3 pos, float dist)
        {
            Vector3 v = _m.Velocity; float yaw = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg; Vector3 to = _target - pos; float want = _field != null && dist > 24f ? _glideYaw : Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg; _tree = -1; float err = Mathf.DeltaAngle(yaw, want); _yaw = yaw;
            Vector3 f = new Vector3(v.x, 0, v.z).normalized; float look = Mathf.Clamp(v.magnitude * 1.1f, 10f, 34f);
            // 前方に幹や崖があれば、空いている側へよける
            if (dist > 12f && Physics.SphereCast(pos, 1.1f, (f + Vector3.up * Mathf.Clamp(v.y / 40f, -0.35f, 0.2f)).normalized, out var hit, look, SquirrelMotor.SolidMask, QueryTriggerInteraction.Ignore) && hit.normal.y < 0.6f)
            { bool l = Physics.Raycast(pos, Quaternion.Euler(0, -32, 0) * f, look, SquirrelMotor.SolidMask), r = Physics.Raycast(pos, Quaternion.Euler(0, 32, 0) * f, look, SquirrelMotor.SolidMask); err = l == r ? (Vector3.Dot(Vector3.Cross(Vector3.up, f), hit.normal) >= 0f ? 60f : -60f) : l ? 60f : -60f; }
            float bank = Mathf.Clamp(err / 32f, -1f, 1f); float drop = pos.y - _target.y; bool dive = dist < 16f && Mathf.Abs(err) < 70f || drop > dist * 0.9f + 14f && Mathf.Abs(err) < 25f; if (_m.StateTime < 0.18f) return;
            if (dive) { a.Left = new Vector2(0.75f, bank * 0.6f); a.Right = new Vector2(-0.75f, -bank * 0.6f); return; }
            float pitch = Mathf.Clamp((v.magnitude < 13f ? 0.35f : drop < dist * 0.22f ? -0.28f : 0.08f), -0.5f, 0.5f); float o = Mathf.Sqrt(Mathf.Max(0.05f, 1f - bank * bank * 0.8f)); a.Left = new Vector2(-o, Mathf.Clamp(bank * 0.9f + pitch * (1f - Mathf.Abs(bank)), -1f, 1f)); a.Right = new Vector2(o, Mathf.Clamp(-bank * 0.9f + pitch * (1f - Mathf.Abs(bank)), -1f, 1f));
        }

        // ------------------------------------------------------------ 投げる

        void TryThrow(ref ArmInput a, Vector3 pos)
        {
            if (_s.Carry <= 0 || _t < _throwAt || _m.State == MoveState.Stun) return; var foe = _s.AimAssist(pos + Vector3.up, _s.transform.forward, 34f, _goal == Goal.Chase ? 46f : 30f);
            if (!foe || MatchManager.Instance.TimeLeft > MatchManager.MatchLength - 8f) return;
            // 毎回は投げない。狙いを定める間を置く
            _throwAt = _t + Random.Range(1.6f, 3.4f) / (0.5f + _aggression); if (Random.value < 0.35f + _aggression * 0.6f) a.Throw = true;
        }
    }
}
