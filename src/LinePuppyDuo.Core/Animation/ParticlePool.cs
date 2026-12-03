using System.Collections;

namespace LinePuppyDuo.Core.Animation;

/// <summary>
/// The particle pool, ported 1:1 from the "structure of arrays" pool inside
/// <c>LinePuppyView.kt</c>.
///
/// The Kotlin original keeps nine parallel <c>FloatArray</c>/<c>IntArray</c>
/// buffers plus a separate counter. This port keeps exactly the same layout
/// (and the same "swap with the last element to delete" behaviour) so the
/// simulation stays allocation free.
/// </summary>
public sealed class ParticlePool
{
    /// <summary>
    /// The hard cap on simultaneously alive particles
    /// (Kotlin <c>MAX_PARTICLES</c>).
    /// </summary>
    public const int Capacity = 40;

    private readonly float[] _px = new float[Capacity];
    private readonly float[] _py = new float[Capacity];
    private readonly float[] _pvx = new float[Capacity];
    private readonly float[] _pvy = new float[Capacity];
    private readonly float[] _plife = new float[Capacity];
    private readonly float[] _pmaxLife = new float[Capacity];
    private readonly float[] _psize = new float[Capacity];
    private readonly float[] _pangle = new float[Capacity];
    private readonly ParticleType[] _ptype = new ParticleType[Capacity];

    private int _count;
    private readonly ParticleView _view;

    /// <summary>Creates an empty pool.</summary>
    public ParticlePool()
    {
        _view = new ParticleView(this);
    }

    /// <summary>How many particles are currently alive.</summary>
    public int Count => _count;

    /// <summary>
    /// A live, read-only view of the pool. The view does not copy: it reads
    /// the pool's buffers, so it always shows the current simulation state.
    /// </summary>
    public IReadOnlyList<Particle> Particles => _view;

    /// <summary>
    /// Gets one particle by index.
    /// </summary>
    /// <param name="index">Index in <c>[0, Count)</c>.</param>
    /// <returns>The particle.</returns>
    public Particle this[int index]
    {
        get
        {
            if (index < 0 || index >= _count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return new Particle(
                _ptype[index],
                _px[index],
                _py[index],
                _pvx[index],
                _pvy[index],
                _plife[index],
                _pmaxLife[index],
                _psize[index],
                _pangle[index]);
        }
    }

    /// <summary>
    /// Adds a particle. Does nothing when the pool is full - the Kotlin
    /// original silently drops the spawn in that case.
    /// </summary>
    /// <param name="type">Particle kind.</param>
    /// <param name="x">Spawn x, in design units.</param>
    /// <param name="y">Spawn y, in design units.</param>
    /// <param name="vx">Horizontal velocity, in design units per second.</param>
    /// <param name="vy">Vertical velocity, in design units per second.</param>
    /// <param name="life">Lifetime, in milliseconds.</param>
    /// <param name="size">Shape size, in design units.</param>
    /// <param name="angle">Shape rotation, in degrees.</param>
    public void Spawn(
        ParticleType type,
        float x,
        float y,
        float vx,
        float vy,
        float life,
        float size,
        float angle)
    {
        if (_count >= Capacity)
        {
            return;
        }

        int i = _count;
        _px[i] = x;
        _py[i] = y;
        _pvx[i] = vx;
        _pvy[i] = vy;
        _plife[i] = life;
        _pmaxLife[i] = life;
        _psize[i] = size;
        _pangle[i] = angle;
        _ptype[i] = type;
        _count++;
    }

    /// <summary>
    /// Advances the simulation by one frame.
    /// </summary>
    /// <remarks>
    /// Dead particles are removed by swapping the last element into their
    /// slot (the Kotlin original does exactly this instead of
    /// <c>RemoveAt</c>, so the buffers never have to be shifted). The swapped
    /// in particle is re-examined in the same iteration, because its life has
    /// not been decremented yet.
    /// </remarks>
    /// <param name="dtMs">Elapsed time, in milliseconds.</param>
    public void Update(int dtMs)
    {
        float dtSec = dtMs / 1000f;
        int i = 0;
        while (i < _count)
        {
            _plife[i] -= dtMs;
            if (_plife[i] <= 0f)
            {
                int last = _count - 1;
                _px[i] = _px[last];
                _py[i] = _py[last];
                _pvx[i] = _pvx[last];
                _pvy[i] = _pvy[last];
                _plife[i] = _plife[last];
                _pmaxLife[i] = _pmaxLife[last];
                _psize[i] = _psize[last];
                _pangle[i] = _pangle[last];
                _ptype[i] = _ptype[last];
                _count = last;
                continue;
            }

            _px[i] += _pvx[i] * dtSec;
            _py[i] += _pvy[i] * dtSec;
            i++;
        }
    }

    /// <summary>Removes every particle.</summary>
    public void Clear() => _count = 0;

    /// <summary>
    /// A read-only view over the pool's buffers; it re-reads the pool on every
    /// access so it never has to be refreshed by the caller.
    /// </summary>
    private sealed class ParticleView : IReadOnlyList<Particle>
    {
        private readonly ParticlePool _pool;

        public ParticleView(ParticlePool pool) => _pool = pool;

        public int Count => _pool._count;

        public Particle this[int index] => _pool[index];

        public IEnumerator<Particle> GetEnumerator()
        {
            int count = _pool._count;
            for (int i = 0; i < count; i++)
            {
                yield return _pool[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
