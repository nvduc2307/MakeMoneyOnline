using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.reSearch.viewModel;

namespace ManageLogin.tools.gTrends.viewModel
{
    /// <summary>Phân trang trên danh sách đã có đủ trong bộ nhớ: <see cref="Items"/> là các dòng của trang hiện tại.</summary>
    public class Pager<T> : ObservableObject
    {
        private IReadOnlyList<T> _source = Array.Empty<T>();
        private int _pageIndex;
        private int _pageSize;
        private int _totalCount;
        private int _totalPages = 1;
        private string _rangeText = "0 kết quả";

        public Pager(int pageSize, params int[] pageSizes)
        {
            _pageSize = pageSize;
            PageSizes = pageSizes;
            PrevPageCommand = new RelayCommand(() => GoTo(_pageIndex - 1), () => _pageIndex > 0);
            NextPageCommand = new RelayCommand(() => GoTo(_pageIndex + 1), () => _pageIndex < _totalPages - 1);
            GoToPageCommand = new RelayCommand<int>(number => GoTo(number - 1));
        }

        public ObservableCollection<T> Items { get; } = new();

        /// <summary>Các nút số trang (Number = 0 là dấu "…").</summary>
        public ObservableCollection<PageButton> Pages { get; } = new();

        public IReadOnlyList<int> PageSizes { get; }

        public RelayCommand PrevPageCommand { get; }
        public RelayCommand NextPageCommand { get; }
        public RelayCommand<int> GoToPageCommand { get; }

        public int TotalCount { get => _totalCount; private set => SetProperty(ref _totalCount, value); }
        public int TotalPages { get => _totalPages; private set => SetProperty(ref _totalPages, value); }
        public string RangeText { get => _rangeText; private set => SetProperty(ref _rangeText, value); }

        public int PageSize
        {
            get => _pageSize;
            set
            {
                if (!SetProperty(ref _pageSize, value)) return;
                _pageIndex = 0;
                Refresh();
            }
        }

        /// <summary>Nạp danh sách mới (về trang đầu, hoặc giữ trang hiện tại nếu <paramref name="keepPage"/>).</summary>
        public void SetSource(IReadOnlyList<T> source, bool keepPage = false)
        {
            _source = source;
            if (!keepPage) _pageIndex = 0;
            Refresh();
        }

        private void GoTo(int index)
        {
            if (index < 0 || index >= _totalPages || index == _pageIndex) return;
            _pageIndex = index;
            Refresh();
        }

        private void Refresh()
        {
            TotalCount = _source.Count;
            TotalPages = Math.Max(1, (int)Math.Ceiling(TotalCount / (double)_pageSize));
            if (_pageIndex >= TotalPages) _pageIndex = TotalPages - 1;

            var skip = _pageIndex * _pageSize;
            var page = _source.Skip(skip).Take(_pageSize).ToList();

            Items.Clear();
            foreach (var item in page) Items.Add(item);

            RangeText = TotalCount == 0 ? "0 kết quả" : $"{skip + 1}–{skip + page.Count} / {TotalCount}";

            Pages.Clear();
            foreach (var b in BuildPageWindow(_pageIndex + 1, TotalPages)) Pages.Add(b);

            PrevPageCommand.NotifyCanExecuteChanged();
            NextPageCommand.NotifyCanExecuteChanged();
        }

        /// <summary>Luôn hiện trang đầu, trang cuối và một trang lân cận hai bên trang hiện tại; khoảng hở là "…".</summary>
        private static IEnumerable<PageButton> BuildPageWindow(int cur, int last)
        {
            var show = new SortedSet<int> { 1, last, cur - 1, cur, cur + 1 };
            var prev = 0;
            foreach (var n in show.Where(n => n >= 1 && n <= last))
            {
                if (prev != 0 && n - prev > 1) yield return new PageButton(0, false);
                yield return new PageButton(n, n == cur);
                prev = n;
            }
        }
    }
}
