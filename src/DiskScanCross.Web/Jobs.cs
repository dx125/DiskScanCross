namespace DiskScanCross.Web
{
    internal enum JobState
    {
        Running,
        Completed,
        Failed,
        Canceled
    }

    internal readonly record struct JobSnapshot<TProgress>(JobState State, TProgress? Progress, string? Error)
        where TProgress : struct;

    /// <summary>One background operation with a progress counter and, once finished, a result.</summary>
    internal sealed class Job<TProgress, TResult>
        where TProgress : struct
        where TResult : class
    {
        private readonly object _gate = new();
        private readonly CancellationTokenSource _cancellation = new();
        private TProgress? _progress;
        private JobState _state = JobState.Running;
        private string? _error;
        private TResult? _result;

        public Job(string id, string description)
        {
            Id = id;
            Description = description;
        }

        public string Id { get; }

        /// <summary>What the job works on, for display (paths).</summary>
        public string Description { get; }

        public DateTime StartedUtc { get; } = DateTime.UtcNow;

        public JobSnapshot<TProgress> Snapshot()
        {
            lock (_gate)
            {
                return new JobSnapshot<TProgress>(_state, _progress, _error);
            }
        }

        /// <summary>The result, or null while the job has not completed.</summary>
        public TResult? Result
        {
            get
            {
                lock (_gate)
                {
                    return _state == JobState.Completed ? _result : null;
                }
            }
        }

        public bool IsRunning => Snapshot().State == JobState.Running;

        public void Cancel() => _cancellation.Cancel();

        /// <summary>Starts the work on the thread pool and returns at once.</summary>
        public void Start(Func<Action<TProgress>, CancellationToken, Task<TResult>> work)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    var result = await work(
                        value => { lock (_gate) { _progress = value; } },
                        _cancellation.Token);

                    lock (_gate)
                    {
                        _result = result;
                        _state = JobState.Completed;
                    }
                }
                catch (OperationCanceledException)
                {
                    lock (_gate) { _state = JobState.Canceled; }
                }
                catch (Exception ex)
                {
                    lock (_gate)
                    {
                        _state = JobState.Failed;
                        _error = ex.Message;
                    }
                }
            });
        }
    }

    /// <summary>
    /// Keeps the most recent jobs. A finished scan holds its whole tree in memory, so the number is small
    /// and the oldest finished job is dropped when a new one starts.
    /// </summary>
    internal sealed class JobRegistry<TProgress, TResult>
        where TProgress : struct
        where TResult : class
    {
        private readonly object _gate = new();
        private readonly Dictionary<string, Job<TProgress, TResult>> _jobs = new();
        private readonly int _maxJobs;

        public JobRegistry(int maxJobs) => _maxJobs = maxJobs;

        public Job<TProgress, TResult> Create(string description)
        {
            var job = new Job<TProgress, TResult>(Guid.NewGuid().ToString("N")[..12], description);

            lock (_gate)
            {
                while (_jobs.Count >= _maxJobs)
                {
                    var oldest = _jobs.Values
                        .Where(j => !j.IsRunning)
                        .OrderBy(j => j.StartedUtc)
                        .FirstOrDefault();

                    if (oldest == null)
                    {
                        break; // everything is still running: allow a few more rather than cancel work
                    }

                    _jobs.Remove(oldest.Id);
                }

                _jobs[job.Id] = job;
            }

            return job;
        }

        public Job<TProgress, TResult>? Find(string id)
        {
            lock (_gate)
            {
                return _jobs.TryGetValue(id, out var job) ? job : null;
            }
        }

        public bool Remove(string id)
        {
            Job<TProgress, TResult>? job;
            lock (_gate)
            {
                if (!_jobs.Remove(id, out job))
                {
                    return false;
                }
            }

            job.Cancel();
            return true;
        }
    }
}
