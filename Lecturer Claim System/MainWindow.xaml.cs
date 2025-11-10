using Microsoft.Win32;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;

namespace ClaimSystem
{
    public partial class MainWindow : Window
    {
        private const long MAX_FILE_BYTES = 5 * 1024 * 1024; // 5 MB
        private readonly string[] ALLOWED_EXTENSIONS = new[] { ".pdf", ".doc", ".docx", ".xls", ".xlsx" };

        private readonly string appDataFolder;
        private readonly string filesFolder;
        private readonly string dataFilePath;

        public ObservableCollection<Claim> Claims { get; set; } = new ObservableCollection<Claim>();
        private string uploadedFileFullPath = string.Empty;
        private string uploadedFileOriginalName = string.Empty;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = this; // Bind Claims in XAML DataGrid
            dgClaims.ItemsSource = Claims;

            appDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaimSystem");
            filesFolder = Path.Combine(appDataFolder, "Files");
            dataFilePath = Path.Combine(appDataFolder, "claims.json");

            Directory.CreateDirectory(filesFolder);

            LoadClaimsFromDisk();
        }

        #region Upload & Open file
        private void UploadFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "Documents (*.pdf;*.doc;*.docx;*.xls;*.xlsx)|*.pdf;*.doc;*.docx;*.xls;*.xlsx|All files|*.*",
                Title = "Select Supporting Document"
            };

            if (dlg.ShowDialog() == true)
            {
                var fi = new FileInfo(dlg.FileName);

                if (!ALLOWED_EXTENSIONS.Contains(fi.Extension.ToLower()))
                {
                    MessageBox.Show("Only PDF, DOC, DOCX, XLS and XLSX formats are allowed.", "Invalid File Type", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (fi.Length > MAX_FILE_BYTES)
                {
                    MessageBox.Show($"File too large. Maximum allowed size is {MAX_FILE_BYTES / (1024 * 1024)} MB.", "File Too Large", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                uploadedFileFullPath = dlg.FileName;
                uploadedFileOriginalName = fi.Name;
                txtFilePath.Text = fi.Name;
            }
        }

        private void OpenFile_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button btn)
            {
                var storedPath = btn.Tag as string;
                if (!string.IsNullOrWhiteSpace(storedPath) && File.Exists(storedPath))
                {
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(storedPath) { UseShellExecute = true });
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Unable to open file: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
                else
                {
                    MessageBox.Show("File not found.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }
        #endregion

        #region Submit
        private void SubmitClaim_Click(object sender, RoutedEventArgs e)
        {
            // Basic validation
            if (string.IsNullOrWhiteSpace(txtLecturerName.Text) ||
                string.IsNullOrWhiteSpace(txtHoursWorked.Text) ||
                string.IsNullOrWhiteSpace(txtHourlyRate.Text))
            {
                MessageBox.Show("Please fill in all required fields.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!double.TryParse(txtHoursWorked.Text, out double hours) ||
                !double.TryParse(txtHourlyRate.Text, out double rate))
            {
                MessageBox.Show("Please enter valid numeric values for hours and rate.", "Input Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // handle uploaded file copy
            string storedFilePath = null;
            string origFileName = null;
            if (!string.IsNullOrEmpty(uploadedFileFullPath) && File.Exists(uploadedFileFullPath))
            {
                origFileName = uploadedFileOriginalName;
                var newFileName = Guid.NewGuid().ToString() + Path.GetExtension(uploadedFileFullPath);
                storedFilePath = Path.Combine(filesFolder, newFileName);
                File.Copy(uploadedFileFullPath, storedFilePath, overwrite: true);
            }

            var newClaim = new Claim
            {
                Id = Guid.NewGuid().ToString(),
                LecturerName = txtLecturerName.Text.Trim(),
                HoursWorked = hours,
                HourlyRate = rate,
                TotalAmount = Math.Round(hours * rate, 2),
                Notes = txtNotes.Text.Trim(),
                Status = "Pending",
                DateSubmitted = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                StoredFilePath = storedFilePath,
                OriginalFileName = origFileName
            };

            Claims.Add(newClaim);
            SaveClaimsToDisk();

            MessageBox.Show("Claim submitted successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);

            // Reset form
            txtLecturerName.Clear();
            txtHoursWorked.Clear();
            txtHourlyRate.Clear();
            txtNotes.Clear();
            txtFilePath.Text = "No file selected";
            uploadedFileFullPath = string.Empty;
            uploadedFileOriginalName = string.Empty;
        }
        #endregion

        #region Approve/Reject (row buttons)
        private void ApproveRow_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button btn && btn.Tag is Claim claim)
            {
                claim.Status = "Approved";
                SaveClaimsToDisk();
                dgClaims.Items.Refresh();
                MessageBox.Show($"Claim for {claim.LecturerName} approved.", "Approved", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void RejectRow_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button btn && btn.Tag is Claim claim)
            {
                claim.Status = "Rejected";
                SaveClaimsToDisk();
                dgClaims.Items.Refresh();
                MessageBox.Show($"Claim for {claim.LecturerName} rejected.", "Rejected", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        #endregion

        #region Persistence (JSON)
        private void SaveClaimsToDisk()
        {
            try
            {
                var options = new JsonSerializerOptions { WriteIndented = true };
                var json = JsonSerializer.Serialize(Claims, options);
                File.WriteAllText(dataFilePath, json);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to save claims: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadClaimsFromDisk()
        {
            try
            {
                if (File.Exists(dataFilePath))
                {
                    var json = File.ReadAllText(dataFilePath);
                    var items = JsonSerializer.Deserialize<ObservableCollection<Claim>>(json);
                    if (items != null)
                    {
                        foreach (var c in items) Claims.Add(c);
                    }
                }
            }
            catch
            {
                // Ignored - if load fails don't crash the app
            }
        }
        #endregion
    }

    // Claim model implementing INotifyPropertyChanged so UI updates on property changes
    public class Claim : INotifyPropertyChanged
    {
        public string Id { get; set; }

        private string lecturerName;
        public string LecturerName { get => lecturerName; set { lecturerName = value; OnPropertyChanged(nameof(LecturerName)); } }

        private double hoursWorked;
        public double HoursWorked { get => hoursWorked; set { hoursWorked = value; OnPropertyChanged(nameof(HoursWorked)); } }

        private double hourlyRate;
        public double HourlyRate { get => hourlyRate; set { hourlyRate = value; OnPropertyChanged(nameof(HourlyRate)); } }

        private double totalAmount;
        public double TotalAmount { get => totalAmount; set { totalAmount = value; OnPropertyChanged(nameof(TotalAmount)); } }

        private string notes;
        public string Notes { get => notes; set { notes = value; OnPropertyChanged(nameof(Notes)); } }

        private string status;
        public string Status { get => status; set { status = value; OnPropertyChanged(nameof(Status)); } }

        public string DateSubmitted { get; set; }

        // File properties
        public string StoredFilePath { get; set; } // full path inside app folder
        public string OriginalFileName { get; set; }

        public bool HasFile => !string.IsNullOrEmpty(StoredFilePath) && File.Exists(StoredFilePath);

        public event PropertyChangedEventHandler PropertyChanged;
        void OnPropertyChanged(string prop) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
    }
}