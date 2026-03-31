filter Invoke-Ffplay
{
    $PipeInput = $MyInvocation.ExpectingInput ? "$_" : $null
    Invoke-CliTool -Name 'ffplay' -ArgumentList $args -PrependArguments '-hide_banner' -PipelineInput $PipeInput
}
