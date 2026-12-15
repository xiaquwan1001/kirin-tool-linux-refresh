// Licensed to Kethily Daniel & NDXCode under one or more agreements.
// Kethily Daniel & NDXCode licenses this file to you under the Business Source License 1.1.
// See the LICENSE file in the project root for more information.

/*
 * Copyright (c) 2026 Kethily Daniel & NDXCode. All rights reserved.
 * 
 * Use of this software is governed by the Business Source License included 
 * in the LICENSE file and at www.mariadb.com/bsl11.
 * 
 * Change Date: Four years from the date each version of the Licensed Work 
 * is first publicly distributed.
 * 
 * On the Change Date, in accordance with the Business Source License, 
 * use of this software will be governed by the GNU General Public License v3.0 
 * or later (GPL-3.0-or-later).
 * 
 * Contact Information: https://kirintool.cfd
 */

using Avalonia.Controls;
using Avalonia.Interactivity;
using Kirin_Tool.Models;
using Kirin_Tool.Utils;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;

namespace Kirin_Tool.UI
{
    public partial class PartitionSelectorDialog : Window, INotifyPropertyChanged
    {
        private readonly List<PartitionInfo> _allPartitions = new();
        private ObservableCollection<PartitionInfo> _partitions = new();
        private string _statusText = string.Empty;
        private string _searchText = string.Empty;
        private bool _updatingSelectAll = false;
        private bool? _selectAllState = false;

        /// <summary>The rows currently visible (all entries, or those matching the search box).</summary>
        public ObservableCollection<PartitionInfo> Partitions
        {
            get => _partitions;
            set
            {
                _partitions = value;
                OnPropertyChanged(nameof(Partitions));
            }
        }

        public string StatusText
        {
            get => _statusText;
            set
            {
                _statusText = value;
                OnPropertyChanged(nameof(StatusText));
            }
        }

        public bool HasSelectedPartitions => _allPartitions.Any(p => p.IsSelected);

        public bool? SelectAllState
        {
            get => _selectAllState;
            set
            {
                if (_selectAllState != value)
                {
                    _selectAllState = value;
                    OnPropertyChanged(nameof(SelectAllState));

                    if (!_updatingSelectAll && value.HasValue)
                    {
                        ApplySelectAllState(value.Value);
                    }
                }
            }
        }

        // Assigned only on the confirm path; MainWindow null-checks (line 905) before use.
        public List<PartitionInfo>? SelectedPartitions { get; private set; }
        public bool DialogResult { get; private set; }

        public PartitionSelectorDialog(List<PartitionInfo> partitions)
        {
            InitializeComponent();
            WindowFit.Attach(this);

            _allPartitions = partitions ?? new List<PartitionInfo>();

            foreach (var partition in _allPartitions)
            {
                partition.PropertyChanged += OnPartitionPropertyChanged;
            }

            DataContext = this;
            ApplyFilter();
            UpdateStatusText();
            UpdateSelectAllState();

            this.Closed += OnDialogClosed;
        }

        private void SearchBox_TextChanged(object? sender, TextChangedEventArgs e)
        {
            _searchText = SearchBox?.Text ?? string.Empty;
            ApplyFilter();
            UpdateStatusText();
            UpdateSelectAllState();
        }

        private void ApplyFilter()
        {
            string needle = _searchText.Trim();
            IEnumerable<PartitionInfo> visible = string.IsNullOrEmpty(needle)
                ? _allPartitions
                : _allPartitions.Where(p => p.Name.Contains(needle, StringComparison.OrdinalIgnoreCase));
            Partitions = new ObservableCollection<PartitionInfo>(visible);
        }

        private void OnPartitionPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(PartitionInfo.IsSelected))
            {
                if (!_updatingSelectAll)
                {
                    OnPropertyChanged(nameof(HasSelectedPartitions));
                    UpdateSelectAllState();
                    UpdateStatusText();
                }
            }
        }

        private void UpdateSelectAllState()
        {
            if (Partitions == null || !Partitions.Any())
            {
                SelectAllState = false;
                return;
            }

            var selectedCount = Partitions.Count(p => p.IsSelected);

            if (selectedCount == 0)
                SelectAllState = false;
            else if (selectedCount == Partitions.Count)
                SelectAllState = true;
            else
                SelectAllState = null;
        }

        private void ApplySelectAllState(bool selectAll)
        {
            _updatingSelectAll = true;

            try
            {
                foreach (var partition in Partitions)
                {
                    partition.IsSelected = selectAll;
                }
            }
            finally
            {
                _updatingSelectAll = false;
            }

            OnPropertyChanged(nameof(HasSelectedPartitions));
            UpdateStatusText();
        }

        private void DeselectRedlineButton_Click(object? sender, RoutedEventArgs e)
        {
            _updatingSelectAll = true;
            try
            {
                foreach (var partition in _allPartitions)
                {
                    if (partition.IsRedline) partition.IsSelected = false;
                }
            }
            finally
            {
                _updatingSelectAll = false;
            }

            OnPropertyChanged(nameof(HasSelectedPartitions));
            UpdateSelectAllState();
            UpdateStatusText();
        }

        private void UpdateStatusText()
        {
            if (_allPartitions.Count == 0)
            {
                StatusText = "No partitions available";
                return;
            }

            var selected = _allPartitions.Where(p => p.IsSelected).ToList();
            var totalSize = selected.Sum(p => (long)p.Size);
            var redlineSelected = selected.Count(p => p.IsRedline);
            string text = selected.Count == 0
                ? $"{_allPartitions.Count} partitions available"
                : $"{selected.Count} of {_allPartitions.Count} partitions selected ({FormatBytes(totalSize)})";

            if (selected.Count > 0)
                text += redlineSelected > 0
                    ? $" · {redlineSelected} redline selected"
                    : " · no redline selected";

            if (!string.IsNullOrEmpty(_searchText.Trim()))
                text += $" · showing {Partitions.Count} match(es)";

            StatusText = text;
        }

        private string FormatBytes(long bytes)
        {
            if (bytes == 0) return "0 B";

            double size = bytes;
            string[] units = { "B", "KB", "MB", "GB" };
            int unitIndex = 0;

            while (size >= 1024 && unitIndex < units.Length - 1)
            {
                size /= 1024;
                unitIndex++;
            }

            return $"{size:F1} {units[unitIndex]}";
        }

        private void FlashButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            SetSelectedPartitions();
            this.Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            this.Close();
        }

        public void SetSelectedPartitions()
        {
            // Filtering must never drop the selection: return every ticked row, visible or not.
            SelectedPartitions = _allPartitions.Where(p => p.IsSelected).ToList();
        }

        private void OnDialogClosed(object? sender, EventArgs args)
        {
            foreach (var partition in _allPartitions)
            {
                partition.PropertyChanged -= OnPartitionPropertyChanged;
            }

            this.Closed -= OnDialogClosed;
        }

        // CLR (non-AvaloniaProperty) properties notify through INotifyPropertyChanged. AvaloniaObject already
        // declares a typed PropertyChanged (AvaloniaPropertyChangedEventArgs) and implements INPC explicitly,
        // so this is the interface implementation again - not a public event shadowing the base one. Bindings
        // resolve it through the interface; `x.PropertyChanged` keeps meaning Avalonia's typed event.
        private PropertyChangedEventHandler? _inpcPropertyChanged;

        event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
        {
            add => _inpcPropertyChanged += value;
            remove => _inpcPropertyChanged -= value;
        }

        protected virtual void OnPropertyChanged(string propertyName)
        {
            _inpcPropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
