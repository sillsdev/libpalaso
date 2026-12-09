// --------------------------------------------------------------------------------------------
#region // Copyright (c) 2026, SIL Global. All Rights Reserved.
// <copyright from='2026' to='2026' company='SIL Global'>
//		Copyright (c) 2026, SIL Global. All Rights Reserved.
//
//		Distributable under the terms of the MIT License (https://sil.mit-license.org/)
// </copyright>
#endregion
// --------------------------------------------------------------------------------------------
using System;
using System.Drawing;
using System.Windows.Forms;
using L10NSharp;
using SIL.Core.Desktop.Privacy;
using static System.Environment;
using static System.Windows.Forms.MessageBoxIcon;

namespace SIL.Windows.Forms.Privacy
{
	/// <summary>
	/// A dialog that allows the user to enable or disable analytics tracking for the current
	/// product, and optionally apply that decision globally to other desktop software published
	/// by the same organization.
	/// </summary>
	/// <remarks>
	/// NOTE: The layout and function of this dialog is similar to the installer's PrivacyDlg in
	/// Analytics.wxs (SIL.Installer) — but the global checkbox/note wording here is intentionally
	/// different. Because the user typically interacts with this dialog only after making some
	/// kind of prior decision (in this or another product, often via the installer), the global
	/// checkbox in this dialog is only enabled when the product-level decision is changed;
	/// therefore the "Apply this change..." wording is more meaningful and accurate here than
	/// the wording used in the installer version of the dialog.
	/// </remarks>
	public partial class PrivacyDlg : Form
	{
		private readonly bool _initialAnalyticsEnabledValue;
		private readonly bool _initialGlobalInSync;
		private readonly IAnalyticsConsent _analyticsImpl;
		private readonly string _fmtDescription;
		private readonly string _fmtProductCheckboxLabel;
		private readonly string _fmtOrganizationCheckboxLabel;

		public Color RestartLabelColor
		{
			get => _labelRestartNote.ForeColor;
			set => _labelRestartNote.ForeColor = value;
		}

		public PrivacyDlg(IAnalyticsConsent analyticsImpl)
		{
			_analyticsImpl = analyticsImpl ?? throw new ArgumentNullException(nameof(analyticsImpl));

			InitializeComponent();

			_fmtDescription = _labelDescription.Text;
			_fmtProductCheckboxLabel = _chkProductAnalytics.Text;
			_fmtOrganizationCheckboxLabel = _chkPropagateDecisionGlobally.Text;

			_initialAnalyticsEnabledValue = _analyticsImpl.AllowTracking;

			// The Global checkbox is initially unchecked and disabled.
			// It asks whether the product-level decision should be applied globally, but at
			// startup no new decision has been made yet.
			// If a global decision already exists, the product checkbox reflects either that
			// global value or a product-specific override.
			// Regardless, the Global checkbox remains unchecked and disabled until the user
			// changes the product-level checkbox.
			var globalValue = _analyticsImpl.OrganizationAnalyticsEnabled;
			_initialGlobalInSync = globalValue == _initialAnalyticsEnabledValue;

			// Populate checkboxes from current runtime state.
			_chkProductAnalytics.Checked = _initialAnalyticsEnabledValue;
			SetInitialGlobalCheckboxState();

			_chkProductAnalytics.CheckedChanged += HandleCheckboxChanged;
			_chkPropagateDecisionGlobally.CheckedChanged += HandleCheckboxChanged;
		}

		protected override void OnLoad(EventArgs e)
		{
			base.OnLoad(e);

			_labelDescription.Text = string.Format(_fmtDescription,
				_analyticsImpl.ProductName, _analyticsImpl.OrganizationName);
			_chkProductAnalytics.Text = string.Format(_fmtProductCheckboxLabel,
				_analyticsImpl.ProductName);
			_chkPropagateDecisionGlobally.Text = string.Format(_fmtOrganizationCheckboxLabel,
				_analyticsImpl.OrganizationName);
		}

		private void HandleCheckboxChanged(object sender, EventArgs e)
		{
			if (_chkProductAnalytics.Checked == _initialAnalyticsEnabledValue)
				SetInitialGlobalCheckboxState();
			else
				_chkPropagateDecisionGlobally.Enabled = true;

			// Show the restart note whenever the global checkbox is checked and clicking OK
			// would write a new or changed value to the shared SIL analytics registry key.
			var globalWillChange = _chkPropagateDecisionGlobally.Checked &&
				(_chkProductAnalytics.Checked != _initialAnalyticsEnabledValue || !_initialGlobalInSync);
			_labelRestartNote.Visible = globalWillChange;
		}
		private void SetInitialGlobalCheckboxState()
		{
			_chkPropagateDecisionGlobally.Checked = false;
			_chkPropagateDecisionGlobally.Enabled = false;
		}

		private void HandleOkButtonClick(object sender, EventArgs e)
		{
			DialogResult = DialogResult.OK;

			if (_chkProductAnalytics.Checked != _initialAnalyticsEnabledValue)
			{
				try
				{
					_analyticsImpl.Update(_chkProductAnalytics.Checked,
						_chkPropagateDecisionGlobally.Checked);
				}
				catch (UnauthorizedAccessException exception)
				{
					MessageBox.Show(LocalizationManager.GetString(
							"PrivacyDialog.UnauthorizedAccess",
							"Sorry. Your preferences could not be saved.") +
					                NewLine + NewLine + exception.Message,
						$"{_analyticsImpl.ProductName} - {Text}", MessageBoxButtons.OK,
						Warning);

					DialogResult = DialogResult.Cancel;
				}
			}

			Close();
		}
	}
}
