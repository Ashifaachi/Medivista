from django import forms
from django.contrib.auth.models import User

from core.views import style_form

from .models import Doctor, Staff


class LoginForm(forms.Form):
    username = forms.CharField(
        widget=forms.TextInput(attrs={'class': 'form-control', 'placeholder': 'Username', 'autofocus': True})
    )
    password = forms.CharField(
        widget=forms.PasswordInput(attrs={'class': 'form-control', 'placeholder': 'Password'})
    )


class PersonWithLoginForm(forms.ModelForm):
    """ModelForm for Doctor / Staff that also creates or updates the linked login (User)."""
    first_name = forms.CharField(max_length=150)
    last_name = forms.CharField(max_length=150, required=False)
    email = forms.EmailField(required=False)
    username = forms.CharField(max_length=150)
    password = forms.CharField(widget=forms.PasswordInput, required=False,
                               help_text='Required for new accounts. Leave blank to keep the current password.')

    login_fields = ['first_name', 'last_name', 'email', 'username', 'password']

    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        user = getattr(self.instance, 'user', None) if self.instance.pk else None
        if user:
            for name in ('first_name', 'last_name', 'email', 'username'):
                self.fields[name].initial = getattr(user, name)
        # show login fields first
        order = self.login_fields + [f for f in self.fields if f not in self.login_fields]
        self.order_fields(order)
        style_form(self)

    def clean_username(self):
        username = self.cleaned_data['username']
        qs = User.objects.filter(username=username)
        if self.instance.pk:
            qs = qs.exclude(pk=self.instance.user_id)
        if qs.exists():
            raise forms.ValidationError('This username is already taken.')
        return username

    def clean(self):
        cleaned = super().clean()
        if not self.instance.pk and not cleaned.get('password'):
            self.add_error('password', 'Set a password for the new account.')
        return cleaned

    def save(self, commit=True):
        obj = super().save(commit=False)
        user = obj.user if obj.pk else User()
        for name in ('first_name', 'last_name', 'email', 'username'):
            setattr(user, name, self.cleaned_data[name])
        if self.cleaned_data.get('password'):
            user.set_password(self.cleaned_data['password'])
        user.save()
        obj.user = user
        if commit:
            obj.save()
        return obj


class DoctorForm(PersonWithLoginForm):
    class Meta:
        model = Doctor
        fields = ['department', 'specialization', 'qualification', 'experience_years', 'phone', 'address',
                  'joining_date', 'consultation_fee', 'is_active']


class StaffForm(PersonWithLoginForm):
    class Meta:
        model = Staff
        fields = ['department', 'role', 'phone', 'address', 'joining_date', 'salary', 'is_active']


class ProfileForm(forms.ModelForm):
    class Meta:
        model = User
        fields = ['first_name', 'last_name', 'email']

    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        style_form(self)
