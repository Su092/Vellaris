$file = 'Assets/_Game/Scripts/UI/SceneLoadingView.cs'
$text = Get-Content -Raw -Encoding UTF8 -LiteralPath $file
$text = $text.Replace('Resources.Load<Texture2D>("LoadingChase")', 'Resources.Load<Texture2D>("com_atlas_LoadingChase")')
$text = $text.Replace('"Missing LoadingChase animation."', '"Missing com_atlas_LoadingChase animation."')
[IO.File]::WriteAllText((Resolve-Path $file), $text, [Text.UTF8Encoding]::new($false))
